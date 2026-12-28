// SpeechToTextManager.cs
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Debug = UnityEngine.Debug;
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
    [SerializeField] private int sampleRate = 16000;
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
    [SerializeField] private LocalizedString transcribingMessage;
    [SerializeField] private LocalizedString selectMessage;


    // Languages the number words and name matching support, as Whisper codes. Greek is the default.
    private static readonly string[] SpeechLanguages = { "el", "en" };
    private static readonly List<string> SpeechLanguageNames = new List<string> { "Ελληνικά", "English" };
    private const string SpeechLanguageKey = "SpeechLanguage";
    private int speechLanguage;

    private string whisperExePath;
    private string modelBinPath;

    private bool isRecording;
    private float recordingStarted;
    private AudioClip clip;
    private CancellationTokenSource cts;
    private Mode currentMode = Mode.SelectingEntry;
    private int selectedRowIndex = -1;
    private string currentStatusKey = "Idle"; // or "Listening", etc.




    private void Awake()
    {
        InitializeWhisperPaths();
        if (File.Exists(SavedSettings.ModelPath)) modelBinPath = SavedSettings.ModelPath;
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
        modelPathText.text = Path.GetFileName(modelBinPath);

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
        // ensure only .bin model files are shown
        FileBrowser.SetFilters(true, new FileBrowser.Filter("Whisper Models", ".bin"));
        FileBrowser.SetDefaultFilter(".bin");

        FileBrowser.ShowLoadDialog(
            paths =>
            {
                string chosen = paths[0];
                if (File.Exists(chosen))
                {
                    modelBinPath = chosen;
                    SavedSettings.ModelPath = chosen;
                    modelPathText.text = Path.GetFileName(chosen);
                    Debug.Log($"[Whisper] User selected model: {chosen}");
                }
            },
            () => Debug.Log("[Whisper] Model selection canceled"),
            FileBrowser.PickMode.Files,
            false,
            null,
            null,
            "Select Whisper Model",
            "Use"
        );
    }



    private void InitializeWhisperPaths()
    {
        string fileName = (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            ? "whisper.exe"
            : "whisper-cli";

        var matches = Directory.GetFiles(Application.streamingAssetsPath, fileName, SearchOption.AllDirectories);
        if (matches.Length == 0)
        {
            Debug.LogError($"[Whisper] Binary not found: {fileName}");
            return;
        }

        string src = matches[0];
        string dest = Path.Combine(Application.persistentDataPath, fileName);
        if (!File.Exists(dest))
        {
            File.Copy(src, dest, true);
#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            try
            {
                var chmod = new ProcessStartInfo
                {
                    FileName = "/bin/chmod",
                    Arguments = $"+x \"{dest}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(chmod).WaitForExit();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Whisper] chmod failed: {e}");
            }
#endif
        }
        whisperExePath = dest;

        string modelsDir = Path.Combine(Application.streamingAssetsPath, "models");
        if (!Directory.Exists(modelsDir))
        {
            Debug.LogError($"[Whisper] Models folder not found: {modelsDir}");
            return;
        }

        var bins = Directory.GetFiles(modelsDir, "*.bin", SearchOption.AllDirectories);
        if (bins.Length == 0)
        {
            Debug.LogError($"[Whisper] No .bin found in {modelsDir}");
            return;
        }
        modelBinPath = bins[0];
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
            : string.IsNullOrEmpty(whisperExePath) ? "whisper_missing"
            : !File.Exists(modelBinPath) ? "model_missing"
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
        clip = Microphone.Start(null, false, maxDurationSec, sampleRate);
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

        if (!SpeechDetector.HasSpeech(mono, sampleRate))
        {
            ShowError("no_audio");
            return;
        }

        string wavPath = Path.Combine(Application.persistentDataPath, "recording.wav");
        statusText.text = L("saving");
        Task.Run(() => WriteWavFile(wavPath, mono, 1, sampleRate))
            .ContinueWith(_ => _ = TranscribeAsync(wavPath), TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static void WriteWavFile(string filepath, float[] samples, int channels, int sampleRate)
    {
        byte[] bytes = ConvertSamplesToWav(samples, channels, sampleRate);
        File.WriteAllBytes(filepath, bytes);
    }

    private static byte[] ConvertSamplesToWav(float[] samples, int channels, int sampleRate)
    {
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8))
        {
            int dataSize = samples.Length * 2;
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(sampleRate * channels * 2);
            bw.Write((short)(channels * 2));
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);
            foreach (var f in samples)
            {
                short v = (short)(Mathf.Clamp(f, -1f, 1f) * short.MaxValue);
                bw.Write(v);
            }
            bw.Flush();
            return ms.ToArray();
        }
    }

    private async Task TranscribeAsync(string wavPath)
{
    cts?.Cancel();
    cts = new CancellationTokenSource();
    currentStatusKey = "Transcribing...";
    transcribingMessage.StringChanged += value =>
    {
        if (currentStatusKey == "Transcribing...")
            statusText.text = value;
    };
    transcribingMessage.RefreshString();

    try
    {
        string output = await RunWhisperProcessAsync(wavPath, cts.Token);
        var lines = new List<string>();
        foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Regex.Match(line, @"^\[\d{2}:\d{2}:\d{2}\.\d+\s*-->\s*\d{2}:\d{2}:\d{2}\.\d+\]\s*(.+)$");
            if (m.Success) lines.Add(m.Groups[1].Value.Trim());
        }
        string clean = string.Join(" ", lines);
        statusText.text = L("done");
        Debug.Log($"[Whisper] {clean}");
        ProcessTranscript(clean);
    }
    catch (OperationCanceledException)
    {
        statusText.text = L("cancel");
        currentStatusKey = "Idle";
    }
    catch (Exception e)
    {
        Debug.LogException(e);
        ShowError("transcription_failed");
        currentStatusKey = "Idle";
    }
    finally
    {
        // ---- DELETE TEMP FILE ----
        try
        {
            if (File.Exists(wavPath))
                File.Delete(wavPath);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"Could not delete temp WAV: {ex.Message}");
        }
    }
}

    private Task<string> RunWhisperProcessAsync(string filePath, CancellationToken token)
    {
        return Task.Run(() =>
        {
            string modelArg = modelBinPath.Replace("\\", "/");
            string fileArg = filePath.Replace("\\", "/");
            int threads = Mathf.Clamp(Environment.ProcessorCount, 1, 16); // Whisper itself only uses 4
            string args = $"-m \"{modelArg}\" -t {threads} -f \"{fileArg}\" -l {SpeechLanguages[speechLanguage]}";
            Debug.Log($"[Whisper] Executing: {whisperExePath} {args}");
            var psi = new ProcessStartInfo
            {
                FileName = whisperExePath,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var sb = new StringBuilder();
            string lastError = "";
            using (var proc = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                proc.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) lock (sb) sb.AppendLine(e.Data); };
                proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) lastError = e.Data; };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                while (!proc.WaitForExit(100))
                {
                    if (token.IsCancellationRequested)
                    {
                        proc.Kill();
                        token.ThrowIfCancellationRequested();
                    }
                }
                proc.WaitForExit(); // also waits for the redirected output to be fully read
                if (proc.ExitCode != 0)
                    throw new InvalidOperationException(lastError);
                return sb.ToString();
            }
        }, token);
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
        if (excelLoader != null)
        {
            excelLoader.Failed -= ShowError;
            excelLoader.Loaded -= OnGradebookLoaded;
            excelLoader.Noticed -= ShowNotice;
        }
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        transcribingMessage.StringChanged -= value => statusText.text = value;
        selectMessage.StringChanged -= OnSelectStringChanged;
    }

}
