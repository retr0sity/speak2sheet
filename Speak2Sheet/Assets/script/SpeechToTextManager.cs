using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SimpleFileBrowser;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// Listens, recognises what was said and carries it out. Hands-free, it keeps listening and notices
/// by itself when somebody has finished speaking; otherwise a button starts and stops every recording.
/// </summary>
public class SpeechToTextManager : MonoBehaviour
{
    [SerializeField] private ExcelLoader excelLoader;
    [SerializeField] private VoicePanel panel;
    [SerializeField] private SettingsPanel settings;
    [SerializeField] private UnsavedDialog unsavedDialog;
    [SerializeField] private RecoveryWindow recoveryWindow;
    [SerializeField] private Updater updater;
    [SerializeField] private WhatsNew whatsNew;
    [SerializeField] private Tour tour;
    [SerializeField] private Sounds sounds;
    [SerializeField] private LanguageCard languageCard;
    [SerializeField] private int maxDurationSec = 60;
    [Tooltip("Hands-free listening stops after this long without speech")]
    [SerializeField] private int maxSilenceSec = 600;

    [Header("Settings")]
    [SerializeField] private Toggle handsFreeToggle;
    [SerializeField] private Toggle soundsToggle;
    [SerializeField] private Button selectModelButton;
    [SerializeField] private TMP_Text modelPathText;
    [SerializeField] private SegmentedControl speechLanguages; // in the order of SpeechLanguages
    [SerializeField] private SegmentedControl pauses; // in the order of Pauses

    // Languages the number words and name matching support. Greek is the default.
    private static readonly string[] SpeechLanguages = { "el", "en" };
    private const string SpeechLanguageKey = "SpeechLanguage";
    private int speechLanguage;

    private string modelPath;
    private Task<SpeechEngine> engine; // loading or loaded

    private readonly MicrophoneFeed microphone = new MicrophoneFeed(SpeechEngine.SampleRate);
    private static readonly double[] Pauses = { 0.6, 0.9, 1.5 }; // seconds
    private readonly SpeechSegmenter segmenter = new SpeechSegmenter(SpeechEngine.SampleRate);
    private readonly List<float> recording = new List<float>(); // when not hands-free
    private readonly Queue<float[]> utterances = new Queue<float[]>();
    private bool isListening, isRecognising;

    // Recognition of what was probably said, started before the pause after it is over
    private float[] draft;
    private Task<string> draftTranscript = Task.FromResult("");
    private const float SlowRecognition = 1; // seconds; then a wrong guess costs more than a right one saves
    private float recognitionTime;

    private float lastHeard; // or when the recording started
    private int fileNumber;  // tells results for a file that was closed meanwhile

    private readonly GradingDialogue dialogue = new GradingDialogue();
    private readonly LanguageHint languageHint = new LanguageHint();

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

        handsFreeToggle.SetIsOnWithoutNotify(SavedSettings.HandsFree);
        handsFreeToggle.onValueChanged.AddListener(OnHandsFreeChanged);
        soundsToggle.SetIsOnWithoutNotify(SavedSettings.Sounds);
        soundsToggle.onValueChanged.AddListener(on => SavedSettings.Sounds = on);

        speechLanguage = Mathf.Max(0, Array.IndexOf(SpeechLanguages, PlayerPrefs.GetString(SpeechLanguageKey, SpeechLanguages[0])));
        speechLanguages.Show(speechLanguage);
        speechLanguages.Changed += OnSpeechLanguageChanged;
        pauses.Show(SavedSettings.Pause);
        pauses.Changed += OnPauseChanged;
        OnPauseChanged(SavedSettings.Pause);
        languageCard.Accepted += OnOtherLanguageAccepted;

        excelLoader.Failed += ShowError;
        excelLoader.Loaded += OnGradebookLoaded;
        excelLoader.Noticed += ShowStatus;
        excelLoader.ChangedByHand += dialogue.ChangedByHand;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        ShowPrompt();
        ShowStatus("idle");
    }

    private void OnPauseChanged(int index)
    {
        SavedSettings.Pause = index;
        segmenter.PauseSeconds = Pauses[index];
    }

    private void OnDestroy()
    {
        fileNumber++;
        microphone.Stop();
        UnloadEngine();
        if (excelLoader != null)
        {
            excelLoader.Failed -= ShowError;
            excelLoader.Loaded -= OnGradebookLoaded;
            excelLoader.Noticed -= ShowStatus;
            excelLoader.ChangedByHand -= dialogue.ChangedByHand;
        }
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void Update()
    {
        if (microphone.IsRunning) Listen(microphone.Read());
        else if (isListening && Time.realtimeSinceStartup - lastHeard > 1)
        {
            StopListening();
            ShowError("mic_missing"); // unplugged
        }

        if (!isRecognising && utterances.Count > 0) _ = RecogniseAsync(utterances.Dequeue());

        if (Input.GetKeyDown(KeyCode.Space) && !IsBusyElsewhere()) OnRecordButtonClicked();
    }

    /// <summary>While a window is open or a cell is edited, neither the Space key nor speech is meant for grading.</summary>
    private bool IsBusyElsewhere()
    {
        if (FileBrowser.IsOpen || settings.IsOpen || unsavedDialog.IsOpen || recoveryWindow.IsOpen || updater.IsOpen || whatsNew.IsOpen || tour.IsBusy) return true;
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    // --- For the tour ---

    /// <summary>Raised after something that was said, or a click on a student, was carried out.</summary>
    public event Action<ReplyKind> Carried;

    /// <summary>Whether listening may start without a click, for example after opening a gradebook.</summary>
    public bool ListensByItself { get; set; } = true;

    public bool IsListening => isListening;
    public string Language => SpeechLanguages[speechLanguage];

    /// <summary>The student whose grade is expected, or -1.</summary>
    public int Student => dialogue.Student;

    public void Pick(int student) => Carry(dialogue.Pick(student));

    /// <summary>Does the same as when it is said.</summary>
    public void Hear(string words) => Carry(words);

    public void UseLanguage(string code)
    {
        int index = Array.IndexOf(SpeechLanguages, code);
        if (index == speechLanguage) return;
        speechLanguages.Show(index);
        OnSpeechLanguageChanged(index);
    }

    // --- Messages ---

    /// <summary>Shows a message that has nothing to do with speech.</summary>
    public void Announce(string key, params object[] args) => ShowStatus(key, args);

    /// <summary>Adds a button to the message, until the next one.</summary>
    public void OfferMore(string key, Action clicked) => panel.ShowMore(Texts.Get(key), clicked);

    private void ShowStatus(string key, params object[] args) => SetStatus(key, args, false);

    private void ShowError(string key, string arg = null)
    {
        Debug.LogWarning($"[Speech] {key}");
        SetStatus(key, arg == null ? new object[0] : new object[] { arg }, true);
        sounds.Problem();
    }

    private void SetStatus(string key, object[] args, bool isError)
    {
        status = (key, args, isError);
        panel.ShowStatus(Texts.Get(key, args), isError);
        if (key == "wrote") panel.ShowGrade((string)args[1], (string)args[0], false);
        else if (key == "rewrote") panel.ShowGrade((string)args[1], Texts.Get("grade_was", args[0], args[2]), true);
        else if (key == "guessed") panel.ShowGrade((string)args[1], Texts.Get("grade_heard", args[0], args[2]), true);
    }

    /// <summary>Tells the user what to say next.</summary>
    private void ShowPrompt()
    {
        if (!excelLoader.IsLoaded)
            panel.ShowPrompt(Texts.Get("prompt_open"), Texts.Get("hint_open"), -1);
        else if (dialogue.Student >= 0)
            panel.ShowPrompt(excelLoader.StudentName(RowOf(dialogue.Student)), Texts.Get("hint_grade"), 1);
        else if (dialogue.IsChoosing)
            panel.ShowPrompt(Texts.Get("prompt_choose"), Texts.Get("hint_choose"), 0);
        else
            panel.ShowPrompt(Texts.Get("prompt_student"), Texts.Get("hint_student"), 0);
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
        PlayerPrefs.Save();
        draft = null; // was recognised in the language before
        languageHint.Reset();
        languageCard.Hide();
    }

    private void OnOtherLanguageAccepted()
    {
        int other = 1 - speechLanguage;
        speechLanguages.Show(other);
        OnSpeechLanguageChanged(other);
        ShowStatus(SpeechLanguages[other] == "el" ? "now_greek" : "now_english");
    }

    private void OnHandsFreeChanged(bool on)
    {
        SavedSettings.HandsFree = on;
        StopListening();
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

    /// <summary>Name of the model if it came with the app; null for one of the user's own.</summary>
    public string IncludedModel
    {
        get
        {
            if (!File.Exists(modelPath)) return null;
            string included = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, "models"));
            return Path.GetDirectoryName(Path.GetFullPath(modelPath)) == included ? Path.GetFileNameWithoutExtension(modelPath) : null;
        }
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

    // --- Listening ---

    // A student picked in the previous file must not receive a grade in this one.
    private void OnGradebookLoaded()
    {
        fileNumber++;
        StopListening();
        utterances.Clear();
        dialogue.Reset();
        languageHint.Reset();
        languageCard.Hide();
        ShowDialogue();

        // Opening a gradebook is the wish to grade it. Not before the columns are right, though.
        if (ListensByItself && SavedSettings.HandsFree && excelLoader.HasKnownColumns && ListeningProblem() == null) StartListening();
    }

    private void OnRecordButtonClicked()
    {
        if (!excelLoader.IsLoaded) excelLoader.Open();
        else if (!isListening) TryStartListening();
        else if (SavedSettings.HandsFree)
        {
            StopListening();
            ShowStatus("paused");
        }
        else FinishRecording();
    }

    private void TryStartListening()
    {
        string problem = ListeningProblem();
        if (problem != null) ShowError(problem);
        else
        {
            StartListening();
            ShowStatus("listening");
        }
    }

    private string ListeningProblem()
        => engine == null ? "model_missing"
            : engine.IsFaulted ? EngineProblem(engine.Exception.InnerException)
            : !MicrophoneFeed.IsAvailable ? "mic_missing"
            : null;

    private void StartListening()
    {
        segmenter.Reset();
        recording.Clear();
        microphone.Start();
        lastHeard = Time.realtimeSinceStartup;
        isListening = true;
        panel.SetListening(true);
    }

    public void StopListening()
    {
        microphone.Stop();
        isListening = false;
        panel.SetListening(false);
    }

    private void Listen(float[] samples)
    {
        if (samples.Length == 0) return;

        float loudness = (float)SpeechDetector.Level(samples, 0, samples.Length);
        panel.Level = Mathf.Clamp01(Mathf.Sqrt(loudness) * 2); // the root makes quiet speech visible too

        float seconds = Time.realtimeSinceStartup - lastHeard;
        if (!SavedSettings.HandsFree)
        {
            recording.AddRange(samples);
            panel.ShowStatus($"{Texts.Get("listening")}  {(int)seconds / 60}:{(int)seconds % 60:00}", false);
            if (seconds >= maxDurationSec) FinishRecording();
            return;
        }

        if (IsBusyElsewhere())
        {
            segmenter.Reset();
            return;
        }

        foreach (var utterance in segmenter.Add(samples)) utterances.Enqueue(utterance);
        RecogniseDraft();
        if (segmenter.IsSpeaking) lastHeard = Time.realtimeSinceStartup;
        else if (seconds >= maxSilenceSec)
        {
            StopListening();
            ShowStatus("paused");
        }
    }

    private void FinishRecording()
    {
        StopListening();
        var samples = recording.ToArray();
        if (SpeechDetector.HasSpeech(samples, SpeechEngine.SampleRate)) utterances.Enqueue(samples);
        else ShowError("no_audio");
    }

    // --- Recognition ---

    /// <summary>Uses the pause after an utterance, which hides most of the time that recognition takes.</summary>
    private void RecogniseDraft()
    {
        var samples = segmenter.Draft;
        if (samples == null || samples == draft || isRecognising || !draftTranscript.IsCompleted) return;
        if (engine == null || engine.Status != TaskStatus.RanToCompletion || recognitionTime > SlowRecognition) return;
        draft = samples;
        draftTranscript = Transcribe(samples);
    }

    private async Task<string> Transcribe(float[] samples)
    {
        string language = SpeechLanguages[speechLanguage];
        var speech = await engine;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string transcript = await Task.Run(() => speech.Transcribe(samples, language));
        recognitionTime = (float)watch.Elapsed.TotalSeconds;
        return transcript;
    }

    private async Task RecogniseAsync(float[] samples)
    {
        int file = fileNumber;
        isRecognising = true;
        panel.SetBusy(true);
        try
        {
            string transcript = await (samples == draft ? draftTranscript : Transcribe(samples));
            if (file == fileNumber) Carry(transcript);
        }
        catch (Exception e)
        {
            if (file == fileNumber)
            {
                StopListening();
                ShowError(EngineProblem(e));
            }
        }
        finally
        {
            isRecognising = false;
            if (panel != null) panel.SetBusy(false);
        }
    }

    private static string EngineProblem(Exception e)
    {
        Debug.LogException(e);
        return e is DllNotFoundException ? "engine_missing" : "transcription_failed";
    }

    // --- Grading ---

    private int RowOf(int student) => student + excelLoader.StartRowIndex;

    /// <summary>Carries out what was said.</summary>
    private void Carry(string transcript)
    {
        var reply = dialogue.Hear(transcript, excelLoader.StudentNames, excelLoader.StudentIds);
        Carry(reply);

        bool understood = reply.Kind != ReplyKind.None && reply.Kind != ReplyKind.NoGrade && reply.Kind != ReplyKind.NotFound;
        var advice = languageHint.Hear(transcript, SpeechLanguages[speechLanguage], understood, excelLoader.StudentNames);
        if (advice == LanguageHint.Advice.Show) languageCard.Offer(SpeechLanguages[speechLanguage] != "el");
        else if (advice == LanguageHint.Advice.Hide) languageCard.Hide();
    }

    private void Carry(Reply reply)
    {
        CarryOut(reply);
        Carried?.Invoke(reply.Kind);
    }

    private void CarryOut(Reply reply)
    {
        switch (reply.Kind)
        {
            case ReplyKind.None:
                if (!SavedSettings.HandsFree) ShowError("no_audio");
                return;
            case ReplyKind.NoGrade:
                ShowError("tryagain");
                break;
            case ReplyKind.NotFound:
                ShowError("no_results", reply.Heard);
                return;
            case ReplyKind.Choose:
                ShowDialogue();
                ShowCandidates(reply.Candidates);
                ShowStatus("heard", reply.Heard);
                sounds.Selected();
                return;
            case ReplyKind.Selected:
                ShowDialogue();
                ShowStatus(isListening ? "listening" : "idle");
                sounds.Selected();
                break;
            case ReplyKind.Graded:
                WriteGrade(RowOf(reply.Student), reply.Grade, reply.IsGuess ? reply.Heard : null);
                return;
            case ReplyKind.Undo:
                bool undone = excelLoader.Undo();
                ShowDialogue();
                ShowStatus(undone ? "undone" : "nothing_to_undo");
                sounds.Selected();
                break;
            case ReplyKind.Cancelled:
                ShowDialogue();
                ShowStatus("cancel");
                sounds.Selected();
                return;
            case ReplyKind.Save:
                excelLoader.SaveNow();
                return;
            case ReplyKind.Stop:
                StopListening();
                ShowStatus("paused");
                return;
        }

        // The grade comes next: without hands-free listening, at least save the click for it
        if (ListensByItself && dialogue.Student >= 0 && !isListening && !SavedSettings.HandsFree && reply.Kind != ReplyKind.NoGrade) TryStartListening();
    }

    private void ShowDialogue()
    {
        panel.ClearResults();
        excelLoader.SelectRow(dialogue.Student >= 0 ? RowOf(dialogue.Student) : -1);
        ShowPrompt();
    }

    private void ShowCandidates(List<int> students)
    {
        foreach (int student in students)
            panel.AddResult(student,
                excelLoader.StudentName(RowOf(student)),
                excelLoader.GetCellValue(RowOf(student), excelLoader.IdColumnIndex),
                excelLoader.GetCellValue(RowOf(student), excelLoader.GradeColumnIndex),
                picked => Carry(dialogue.Pick(picked)));
    }

    /// <param name="guessedFrom">What was heard, if that only sounds like the grade.</param>
    private void WriteGrade(int row, decimal value, string guessedFrom)
    {
        string name = excelLoader.StudentName(row);
        string before = excelLoader.GetCellValue(row, excelLoader.GradeColumnIndex);
        string grade = value.ToString("0.##", CultureInfo.InvariantCulture);

        ShowDialogue();
        bool replaces = before != "" && before != grade;
        if (replaces) ShowStatus("rewrote", name, grade, before);
        else if (guessedFrom != null) ShowStatus("guessed", name, grade, guessedFrom);
        else ShowStatus("wrote", name, grade);

        // May replace the message with an error, for example when saving fails
        if (!excelLoader.UpdateCell(row, excelLoader.GradeColumnIndex, grade)) return;
        excelLoader.ShowGrade(row);
        if (status.isError) return;
        if (replaces || guessedFrom != null) sounds.Check();
        else sounds.Written();
    }
}
