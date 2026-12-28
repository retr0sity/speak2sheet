// SpeechToTextManager.cs
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Linq;
using System.Globalization;
using SimpleFileBrowser;
using Speak2Sheet;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;


public class SpeechToTextManager : MonoBehaviour
{

    private enum Mode
    {
        SelectingEntry,
        RecordingGrade
    }
    [Header("UI References")]
    [SerializeField] private Button recordButton;
    [SerializeField] private TMP_Text recordButtonText;
    [SerializeField] private TMP_Text statusText;

    [Header("Recording Settings")]
    [SerializeField] private int maxDurationSec = 60;

    [Header("Excel Integration")]
    [SerializeField] private ExcelLoader excelLoader;

    [Header("UI References (new)")]
    [SerializeField] private GameObject resultsPanel;        // parent panel for the scroll-view
    [SerializeField] private RectTransform resultsContent;   // content under a ScrollRect
    [SerializeField] private GameObject resultItemPrefab;    // a Button + TMP_Text for each candidate

    [Header("Model Selection (optional)")]
    [SerializeField] private Button selectModelButton;     // “Choose Model…” button
    [SerializeField] private TMP_Text modelPathText;       // displays current model path

    [Header("Speech Language")]
    [SerializeField] private TMP_Dropdown speechLanguageDropdown;

    [Header("Localized Messages")]
    [SerializeField] private LocalizedString selectMessage;


    // Languages the number words and name matching support, as language codes. Greek is the default.
    private static readonly string[] SpeechLanguages = { "el", "en" };
    private static readonly List<string> SpeechLanguageNames = new List<string> { "Ελληνικά", "English" };
    private const string SpeechLanguageKey = "SpeechLanguage";
    private int speechLanguage;

    private string modelPath;
    private Task<SpeechEngine> engine; // loading or loaded

    private bool isRecording;
    private float recordingStarted;
    private AudioClip clip;
    private CancellationTokenSource cts;
    private Mode currentMode = Mode.SelectingEntry;
    private int selectedRowIndex = -1;
    private string currentStatusKey = "Idle"; // or "Listening", etc.




    private void Awake()
    {
        modelPath = FindModel();
        LoadEngine();
    }

    private void Start()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        selectMessage.StringChanged += OnSelectStringChanged;

        recordButton.onClick.AddListener(OnRecordButtonClicked);
        // hide result list at start
        resultsPanel.SetActive(false);
        UpdateUI();
        // show default model path
        modelPathText.text = Path.GetFileName(modelPath);

        // wire up the user-override button
        selectModelButton.onClick.AddListener(OnSelectModelClicked);
        speechLanguage = Mathf.Max(0, Array.IndexOf(SpeechLanguages, PlayerPrefs.GetString(SpeechLanguageKey, SpeechLanguages[0])));
        speechLanguageDropdown.ClearOptions();
        speechLanguageDropdown.AddOptions(SpeechLanguageNames);
        speechLanguageDropdown.SetValueWithoutNotify(speechLanguage);
        speechLanguageDropdown.onValueChanged.AddListener(OnSpeechLanguageChanged);

        excelLoader.Failed += ShowError;
        excelLoader.Loaded += OnGradebookLoaded;
        excelLoader.Noticed += ShowNotice;
    }
    
    private void Update()
    {
        // Unity stops the microphone at the limit by itself; without this the recording would be lost.
        if (isRecording && Time.realtimeSinceStartup - recordingStarted >= maxDurationSec)
            StopRecording();

        if (Input.GetKeyDown(KeyCode.Space) && !FileBrowser.IsOpen && !IsTyping())
        {
            OnRecordButtonClicked();
        }
    }

    // A student picked in the previous file must not receive a grade in this one.
    private void OnGradebookLoaded()
    {
        cts?.Cancel();
        currentMode = Mode.SelectingEntry;
        selectedRowIndex = -1;
        foreach (Transform child in resultsContent)
            Destroy(child.gameObject);
        resultsPanel.SetActive(false);
    }

    private static bool IsTyping()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    private void OnSelectStringChanged(string localized)
    {
        if (currentStatusKey == "select") statusText.text = localized;
    }

    private string L(string key)
    {
        var table = LocalizationSettings.StringDatabase.GetTable("SpeechToTextUI");
        if (table != null && table.GetEntry(key) != null)
            return table.GetEntry(key).GetLocalizedString();
        return key; // fallback
    }

    private void OnLocaleChanged(Locale newLocale)
    {
        UpdateUI(); // Will refresh status & button text based on new language
    }


    private void OnSpeechLanguageChanged(int index)
    {
        speechLanguage = index;
        PlayerPrefs.SetString(SpeechLanguageKey, SpeechLanguages[index]);
    }

    private void OnSelectModelClicked()
    {
        FileBrowser.SetFilters(true, new FileBrowser.Filter("Speech models", ".gguf"));
        FileBrowser.SetDefaultFilter(".gguf");

        FileBrowser.ShowLoadDialog(
            paths =>
            {
                if (!File.Exists(paths[0])) return;
                modelPath = paths[0];
                SavedSettings.ModelPath = modelPath;
                modelPathText.text = Path.GetFileName(modelPath);
                LoadEngine();
            },
            null,
            FileBrowser.PickMode.Files,
            false,
            null,
            null,
            "Select Speech Model",
            "Use"
        );
    }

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

    private void UpdateUI()
    {
        recordButtonText.text = isRecording ? L("stop") : L("start");
        statusText.text = isRecording ? L("listening") : L("idle");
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
            : null;
        if (problem != null)
        {
            ShowError(problem);
            return;
        }

        if (Microphone.devices.Length == 0)
        {
            ShowError("mic_missing");
            return;
        }
        clip = Microphone.Start(null, false, maxDurationSec, SpeechEngine.SampleRate);
        recordingStarted = Time.realtimeSinceStartup;
        isRecording = true;
        UpdateUI();
    }

    private void StopRecording()
    {
        // Update first, so that a message set below stays visible
        isRecording = false;
        UpdateUI();

        // The position is 0 again once Unity has stopped at the limit; the clip is full then.
        int pos = Microphone.IsRecording(null) ? Microphone.GetPosition(null) : clip.samples;
        Microphone.End(null);

        if (pos <= 0)
        {
            ShowError("no_audio");
            return;
        }

        float[] raw = new float[pos * clip.channels];
        clip.GetData(raw, 0);
        float[] mono = raw;
        if (clip.channels > 1)
        {
            mono = new float[pos];
            for (int i = 0; i < pos; i++)
            {
                float sum = 0;
                for (int ch = 0; ch < clip.channels; ch++)
                    sum += raw[i * clip.channels + ch];
                mono[i] = sum / clip.channels;
            }
        }

        if (!SpeechDetector.HasSpeech(mono, SpeechEngine.SampleRate))
        {
            ShowError("no_audio");
            return;
        }

        _ = TranscribeAsync(mono);
    }

    private async Task TranscribeAsync(float[] samples)
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        currentStatusKey = "Transcribing...";
        statusText.text = L("transcription");

        try
        {
            string language = SpeechLanguages[speechLanguage];
            var speech = await engine;
            string transcript = await Task.Run(() => speech.Transcribe(samples, language));
            if (token.IsCancellationRequested) return; // another file was opened meanwhile

            Debug.Log($"[Speech] {transcript}");
            statusText.text = L("done");
            ProcessTranscript(transcript);
        }
        catch (Exception e)
        {
            if (token.IsCancellationRequested) return;
            Debug.LogException(e);
            currentStatusKey = "Idle";
            ShowError(engine != null && engine.IsFaulted ? EngineProblem(e) : "transcription_failed");
        }
    }

    private static string EngineProblem(Exception e)
    {
        Debug.LogException(e);
        return e is DllNotFoundException ? "engine_missing" : "transcription_failed";
    }

    private void ProcessTranscript(string transcript)
    {
        currentStatusKey = "Idle";

        transcript = TextNormalizer.RemoveAnnotations(transcript);
        if (!transcript.Any(char.IsLetterOrDigit))
        {
            ShowError("no_audio");
            return;
        }

        if (currentMode == Mode.SelectingEntry)
            HandleSelectionTranscript(transcript);
        else
            HandleGradeTranscript(transcript);
    }

    private void HandleSelectionTranscript(string transcript)
    {
        // 1) strip all punctuation except dot & whitespace, uppercase:
        var clean = Regex
            .Replace(transcript, @"[^\p{L}\p{N}\s\.]", " ")
            .Trim()
            .ToUpperInvariant();

        // 2) extract any digits or number-words from the cleaned string:
        var idQuery = SpokenNumbers.ExtractIdDigits(transcript);
        List<int> matches;

        if (!string.IsNullOrEmpty(idQuery))
            matches = excelLoader.FindRowsById(idQuery);
        else
            matches = excelLoader.FindRowsByName(clean);



        if (matches.Count == 0)
        {
            ShowError("no_results", clean);
            return;
        }

        // populate the scroll view
        // Clear out old items
        foreach (Transform t in resultsContent)
            Destroy(t.gameObject);

        // Log how many we found
        Debug.Log($"[Results] Found {matches.Count} candidate rows");

        // For each match…
        foreach (var row in matches)
        {
            // Instantiate as a child with local transform reset
            var go = Instantiate(resultItemPrefab, resultsContent, false);
            go.SetActive(true);
            var entry = go.GetComponent<ResultEntry>();
            entry.RowIndex = row;

            // Fill in the text
            var txt = go.GetComponentInChildren<TMP_Text>();
            string id = excelLoader.GetCellValue(row, excelLoader.IdColumnIndex);
            string name = excelLoader.GetCellValue(row, excelLoader.NameColumnIndex);
            txt.text = $"{id} – {name}";

            // Hook up the button (clear old listeners first)
            var btn = go.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnMatchSelected(row));
        }

        resultsPanel.SetActive(true);
        currentStatusKey = "select";
        selectMessage.RefreshString();
    }

    /// <summary>
/// Fuzzy‐searches only the first word (surname) in the name column.
/// </summary>
        


    private void OnMatchSelected(int rowIndex)
{
    selectedRowIndex = rowIndex;
    // …do NOT hide the panel any more!

    // highlight the chosen one, lock the rest
    foreach (Transform child in resultsContent)
    {
        var entry = child.GetComponent<ResultEntry>();
        var btn   = child.GetComponent<Button>();
        if (entry.RowIndex == rowIndex)
        {
            // highlight
            btn.image.color       = Color.yellow;
            btn.interactable      = true;
        }
        else
        {
            // lock out
            btn.interactable      = false;
        }
    }

    // switch to grade‐recording mode
    currentMode = Mode.RecordingGrade;
    StartRecording();
}



    private void HandleGradeTranscript(string transcript)
    {
        if (!SpokenNumbers.TryParseGrade(transcript, out decimal value))
        {
            statusText.text = L("tryagain");
            // stay in RecordingGrade so the next Record click will try again
            return;
        }

        string grade = value.ToString("0.##", CultureInfo.InvariantCulture);
        int gradedRow = selectedRowIndex;
        // un‐highlight & re‐enable all entries
        foreach (Transform child in resultsContent)
        {
            var btn = child.GetComponent<Button>();
            btn.image.color = Color.white;
            btn.interactable = true;
        }

        // reset selection state
        currentMode = Mode.SelectingEntry;
        selectedRowIndex = -1;

        statusText.text = $"{L("wrote")} {grade}";
        excelLoader.UpdateCell(gradedRow, excelLoader.GradeColumnIndex, grade); // may replace the status with an error

        foreach (Transform child in resultsContent)
            Destroy(child.gameObject);
    }


    private void ShowNotice(string key, object[] args) => statusText.text = string.Format(L(key), args);

    private void ShowError(string key, string arg = null)
    {
        string message;

        var stringTable = LocalizationSettings.StringDatabase.GetTable("SpeechToTextUI");
        if (stringTable != null && stringTable.GetEntry(key) != null)
        {
            var entry = stringTable.GetEntry(key);
            message = LocalizationSettings.StringDatabase.GetLocalizedString("SpeechToTextUI", key);

            if (!string.IsNullOrEmpty(arg))
                message = string.Format(message, arg);
        }
        else
        {
            // fallback if key is missing
            message = !string.IsNullOrEmpty(arg) ? arg : key;
        }

        Debug.LogError(message);
        statusText.text = $"{GetLocalized("error")}: {message}";
    }
    private string GetLocalized(string key)
    {
        return LocalizationSettings.StringDatabase.GetLocalizedString("SpeechToTextUI", key);
    }

    private void OnDestroy()
    {
        cts?.Cancel();
        UnloadEngine();
        if (excelLoader != null)
        {
            excelLoader.Failed -= ShowError;
            excelLoader.Loaded -= OnGradebookLoaded;
            excelLoader.Noticed -= ShowNotice;
        }
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        selectMessage.StringChanged -= OnSelectStringChanged;
    }

}
