using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SimpleFileBrowser;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Records speech, recognises it, and turns it into a student or a grade.</summary>
public class SpeechToTextManager : MonoBehaviour
{
    private enum Mode
    {
        SelectingEntry,
        RecordingGrade
    }

    [SerializeField] private ExcelLoader excelLoader;
    [SerializeField] private VoicePanel panel;
    [SerializeField] private SettingsPanel settings;
    [SerializeField] private int maxDurationSec = 60;

    [Header("Settings")]
    [SerializeField] private Button selectModelButton;
    [SerializeField] private TMP_Text modelPathText;
    [SerializeField] private SegmentedControl speechLanguages; // in the order of SpeechLanguages

    // Languages the number words and name matching support. Greek is the default.
    private static readonly string[] SpeechLanguages = { "el", "en" };
    private const string SpeechLanguageKey = "SpeechLanguage";
    private int speechLanguage;

    private string modelPath;
    private Task<SpeechEngine> engine; // loading or loaded

    private bool isRecording;
    private float recordingStarted;
    private AudioClip clip;
    private readonly float[] recent = new float[SpeechEngine.SampleRate / 20]; // 50 ms, for the level display
    private CancellationTokenSource cts;
    private Mode currentMode = Mode.SelectingEntry;
    private int selectedRowIndex = -1;

    // The message on screen, kept so that it can be shown again in another language
    private (string key, object[] args, bool isError) status = ("idle", new object[0], false);

    private void Awake()
    {
        modelPath = FindModel();
        LoadEngine();
    }

    private void Start()
    {
        panel.RecordClicked += OnRecordButtonClicked;
        modelPathText.text = Path.GetFileNameWithoutExtension(modelPath);
        selectModelButton.onClick.AddListener(OnSelectModelClicked);

        speechLanguage = Mathf.Max(0, Array.IndexOf(SpeechLanguages, PlayerPrefs.GetString(SpeechLanguageKey, SpeechLanguages[0])));
        speechLanguages.Show(speechLanguage);
        speechLanguages.Changed += OnSpeechLanguageChanged;

        excelLoader.Failed += ShowError;
        excelLoader.Loaded += OnGradebookLoaded;
        excelLoader.Noticed += ShowStatus;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        ShowPrompt();
        ShowStatus("idle");
    }

    private void OnDestroy()
    {
        cts?.Cancel();
        UnloadEngine();
        if (excelLoader != null)
        {
            excelLoader.Failed -= ShowError;
            excelLoader.Loaded -= OnGradebookLoaded;
            excelLoader.Noticed -= ShowStatus;
        }
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void Update()
    {
        if (isRecording)
        {
            float seconds = Time.realtimeSinceStartup - recordingStarted;
            panel.Level = MicrophoneLevel();
            panel.ShowStatus($"{Texts.Get("listening")}  {(int)seconds / 60}:{(int)seconds % 60:00}", false);

            // Unity stops the microphone at the limit by itself; without this the recording would be lost.
            if (seconds >= maxDurationSec) StopRecording();
        }

        if (Input.GetKeyDown(KeyCode.Space) && !FileBrowser.IsOpen && !settings.IsOpen && !IsTyping())
            OnRecordButtonClicked();
    }

    private static bool IsTyping()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    // --- Messages ---

    private void ShowStatus(string key, params object[] args) => SetStatus(key, args, false);

    private void ShowError(string key, string arg = null)
    {
        Debug.LogWarning($"[Speech] {key} {arg}");
        SetStatus(key, arg == null ? new object[0] : new object[] { arg }, true);
    }

    private void SetStatus(string key, object[] args, bool isError)
    {
        status = (key, args, isError);
        panel.ShowStatus(Texts.Get(key, args), isError);
    }

    /// <summary>Tells the user what to say next.</summary>
    private void ShowPrompt()
    {
        if (!excelLoader.IsLoaded)
            panel.ShowPrompt(Texts.Get("prompt_open"), Texts.Get("hint_open"), -1);
        else if (currentMode == Mode.SelectingEntry)
            panel.ShowPrompt(Texts.Get("prompt_student"), Texts.Get("hint_student"), 0);
        else
            panel.ShowPrompt(excelLoader.GetCellValue(selectedRowIndex, excelLoader.NameColumnIndex), Texts.Get("hint_grade"), 1);
    }

    private void OnLocaleChanged(Locale locale)
    {
        ShowPrompt();
        SetStatus(status.key, status.args, status.isError);
    }

    // --- Settings ---

    private void OnSpeechLanguageChanged(int index)
    {
        speechLanguage = index;
        PlayerPrefs.SetString(SpeechLanguageKey, SpeechLanguages[index]);
    }

    private void OnSelectModelClicked()
        => FilePicker.Open("pick_model", "GGUF", new[] { ".gguf" }, path =>
        {
            if (!File.Exists(path)) return;
            modelPath = path;
            SavedSettings.ModelPath = modelPath;
            modelPathText.text = Path.GetFileNameWithoutExtension(modelPath);
            LoadEngine();
        });

    /// <summary>The model chosen in the settings, or else the one that comes with the app.</summary>
    private static string FindModel()
    {
        string chosen = SavedSettings.ModelPath;
        if (chosen.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && File.Exists(chosen)) return chosen;

        string folder = Path.Combine(Application.streamingAssetsPath, "models");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.gguf").FirstOrDefault() ?? "" : "";
    }

    /// <summary>Loads the model in the background, so that the first recording does not wait for it.</summary>
    private void LoadEngine()
    {
        UnloadEngine();
        if (!File.Exists(modelPath)) return;

        bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
        string library = Path.Combine(Application.streamingAssetsPath, windows ? "win" : "linux");
        string model = modelPath;
        engine = Task.Run(() => new SpeechEngine(library, model));
    }

    private void UnloadEngine()
    {
        engine?.ContinueWith(loaded => loaded.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        engine = null;
    }

    // --- Recording ---

    // A student picked in the previous file must not receive a grade in this one.
    private void OnGradebookLoaded()
    {
        cts?.Cancel();
        if (isRecording)
        {
            isRecording = false;
            Microphone.End(null);
        }
        panel.SetActivity(VoicePanel.Activity.Idle);
        StartOver();
    }

    private void StartOver()
    {
        currentMode = Mode.SelectingEntry;
        selectedRowIndex = -1;
        panel.ClearResults();
        excelLoader.SelectRow(-1);
        ShowPrompt();
    }

    private void OnRecordButtonClicked()
    {
        if (isRecording) StopRecording();
        else StartRecording();
    }

    private void StartRecording()
    {
        string problem = !excelLoader.IsLoaded ? "no_file"
            : engine == null ? "model_missing"
            : engine.IsFaulted ? EngineProblem(engine.Exception.InnerException)
            : Microphone.devices.Length == 0 ? "mic_missing"
            : null;
        if (problem != null)
        {
            ShowError(problem);
            return;
        }

        clip = Microphone.Start(null, false, maxDurationSec, SpeechEngine.SampleRate);
        recordingStarted = Time.realtimeSinceStartup;
        isRecording = true;
        status = ("idle", new object[0], false);
        panel.SetActivity(VoicePanel.Activity.Recording);
    }

    private void StopRecording()
    {
        isRecording = false;
        panel.SetActivity(VoicePanel.Activity.Idle);

        // The position is 0 again once Unity has stopped at the limit; the clip is full then.
        int length = Microphone.IsRecording(null) ? Microphone.GetPosition(null) : clip.samples;
        Microphone.End(null);

        if (length <= 0)
        {
            ShowError("no_audio");
            return;
        }

        var samples = new float[length * clip.channels];
        clip.GetData(samples, 0);
        if (clip.channels > 1) samples = MixToMono(samples, clip.channels);

        if (!SpeechDetector.HasSpeech(samples, SpeechEngine.SampleRate))
        {
            ShowError("no_audio");
            return;
        }
        _ = TranscribeAsync(samples);
    }

    private static float[] MixToMono(float[] samples, int channels)
    {
        var mono = new float[samples.Length / channels];
        for (int i = 0; i < samples.Length; i++)
            mono[i / channels] += samples[i] / channels;
        return mono;
    }

    private float MicrophoneLevel()
    {
        int position = Microphone.GetPosition(null) - recent.Length;
        if (position < 0 || clip.channels != 1) return 0;
        clip.GetData(recent, position);
        float loudness = Mathf.Sqrt(recent.Average(sample => sample * sample));
        return Mathf.Clamp01(Mathf.Sqrt(loudness) * 2); // the root makes quiet speech visible too
    }

    // --- Recognition ---

    private async Task TranscribeAsync(float[] samples)
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        ShowStatus("transcription");
        panel.SetActivity(VoicePanel.Activity.Working);

        try
        {
            string language = SpeechLanguages[speechLanguage];
            var speech = await engine;
            string transcript = await Task.Run(() => speech.Transcribe(samples, language));
            if (token.IsCancellationRequested) return; // another file was opened meanwhile

            Debug.Log($"[Speech] {transcript}");
            panel.SetActivity(VoicePanel.Activity.Idle);
            ProcessTranscript(transcript);
        }
        catch (Exception e)
        {
            if (token.IsCancellationRequested) return;
            panel.SetActivity(VoicePanel.Activity.Idle);
            ShowError(EngineProblem(e));
        }
    }

    private static string EngineProblem(Exception e)
    {
        Debug.LogException(e);
        return e is DllNotFoundException ? "engine_missing" : "transcription_failed";
    }

    private void ProcessTranscript(string transcript)
    {
        transcript = TextNormalizer.RemoveAnnotations(transcript);
        if (!transcript.Any(char.IsLetterOrDigit))
            ShowError("no_audio");
        else if (currentMode == Mode.SelectingEntry)
            HandleSelectionTranscript(transcript);
        else
            HandleGradeTranscript(transcript);
    }

    private void HandleSelectionTranscript(string transcript)
    {
        string name = Regex.Replace(transcript, @"[^\p{L}\p{N}\s\.]", " ").Trim().ToUpperInvariant();
        string id = SpokenNumbers.ExtractIdDigits(transcript);
        List<int> matches = string.IsNullOrEmpty(id) ? excelLoader.FindRowsByName(name) : excelLoader.FindRowsById(id);

        panel.ClearResults();
        if (matches.Count == 0)
        {
            ShowError("no_results", transcript.Trim(' ', '.'));
            return;
        }

        foreach (int row in matches)
            panel.AddResult(row,
                excelLoader.GetCellValue(row, excelLoader.NameColumnIndex),
                excelLoader.GetCellValue(row, excelLoader.IdColumnIndex),
                excelLoader.GetCellValue(row, excelLoader.GradeColumnIndex),
                OnMatchSelected);
        ShowStatus("select");
    }

    /// <summary>Picks a student and listens for the grade. Another pick corrects a wrong one.</summary>
    private void OnMatchSelected(int row)
    {
        selectedRowIndex = row;
        currentMode = Mode.RecordingGrade;
        panel.MarkChosen(row);
        excelLoader.SelectRow(row);
        ShowPrompt();
        if (!isRecording) StartRecording();
    }

    private void HandleGradeTranscript(string transcript)
    {
        if (!SpokenNumbers.TryParseGrade(transcript, out decimal value))
        {
            ShowError("tryagain"); // the student stays chosen for another try
            return;
        }

        string grade = value.ToString("0.##", CultureInfo.InvariantCulture);
        int gradedRow = selectedRowIndex;
        StartOver();
        ShowStatus("wrote", grade);
        excelLoader.UpdateCell(gradedRow, excelLoader.GradeColumnIndex, grade); // may replace the status with an error
        excelLoader.FlashGrade(gradedRow);
    }
}
