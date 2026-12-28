using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Networking;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

/// <summary>
/// Looks for a new version once when the app starts, and offers it with a small button that does not interrupt grading.
/// On Windows it can also download and install it; elsewhere it opens the download page.
/// </summary>
public class Updater : MonoBehaviour
{
    private const string Site = "https://github.com/retr0sity/speak2sheet/releases/";
    private const string PackageName = "Win_Update.zip"; // made by ci/pack-release.ps1
    private const string Program = "Speak2Sheet.exe";
    private const string Finish = "-finish-update", Updated = "-updated", Failed = "-update-failed";

    // Not constant, so that a test can offer an update of its own
    private static string latest = "https://api.github.com/repos/retr0sity/speak2sheet/releases/latest";
    private static string downloads = Site + "download/";

    private enum Stage { Nothing, Available, Loading, Ready, Failed }

    [SerializeField] private ExcelLoader excelLoader;
    [SerializeField] private SpeechToTextManager speech;
    [SerializeField] private Toggle checkToggle;

    [Header("Button in the header")]
    [SerializeField] private Button openButton;
    [SerializeField] private TMP_Text openText;

    [Header("Window")]
    [SerializeField] private GameObject window;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text infoText;
    [SerializeField] private GameObject progress;
    [SerializeField] private RectTransform progressBar;
    [SerializeField] private Button newsButton;
    [SerializeField] private Button laterButton;
    [SerializeField] private TMP_Text laterText;
    [SerializeField] private Button actionButton;
    [SerializeField] private TMP_Text actionText;

    private Installation installation;
    private Release release;
    private Stage stage;
    private float loaded; // 0 to 1

    // What is needed of GitHub's description of a release
    [Serializable] private class ReleaseData { public string tag_name; public AssetData[] assets; }
    [Serializable] private class AssetData { public string name, digest, browser_download_url; public long size; }

    public bool IsOpen => window.activeSelf;

    private bool CanInstall => installation != null && release.PackageUrl != null;

    private void Awake()
    {
        openButton.onClick.AddListener(() => window.SetActive(true));
        laterButton.onClick.AddListener(Close);
        newsButton.onClick.AddListener(OpenPage);
        actionButton.onClick.AddListener(Act);
        checkToggle.SetIsOnWithoutNotify(SavedSettings.CheckForUpdates);
        checkToggle.onValueChanged.AddListener(OnCheckChanged);
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Close();
        Show(Stage.Nothing);
    }

    private IEnumerator Start()
    {
        string folder = Path.GetDirectoryName(Application.dataPath);
        if (Application.platform == RuntimePlatform.WindowsPlayer && File.Exists(Path.Combine(folder, Program)))
        {
            installation = new Installation(folder);
            _ = Task.Run(TidyUp);
        }

        yield return null; // after the other messages at the start
        string[] arguments = Environment.GetCommandLineArgs();
        if (arguments.Contains(Updated)) speech.Announce("updated", Application.version);
        else if (arguments.Contains(Failed)) speech.Announce("update_failed");

        if (SavedSettings.CheckForUpdates) yield return Check();
    }

    private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

    private void Update()
    {
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private void TidyUp()
    {
        try { installation.CleanUp(); }
        catch (Exception e) { Debug.LogWarning($"[Update] Could not remove the files of the last update: {e.Message}"); }
    }

    // --- What is shown ---

    private void Close() => window.SetActive(false);

    private void OpenPage() => Application.OpenURL(release.Page);

    private void OnLocaleChanged(Locale locale) => Show(stage);

    private void OnCheckChanged(bool on)
    {
        SavedSettings.CheckForUpdates = on;
        if (on && stage == Stage.Nothing) StartCoroutine(Check());
        else if (!on && stage == Stage.Available) Show(Stage.Nothing);
    }

    private void Show(Stage now)
    {
        stage = now;
        openButton.gameObject.SetActive(stage != Stage.Nothing);
        if (stage == Stage.Nothing) return;

        openText.text = stage == Stage.Loading ? $"{(int)(loaded * 100)} %" : Texts.Get(stage == Stage.Ready ? "update_restart" : "update_open");
        titleText.text = Texts.Get("update_title", release.Version);
        infoText.text = stage == Stage.Loading ? Texts.Get("update_loading")
            : stage == Stage.Ready ? Texts.Get("update_ready")
            : stage == Stage.Failed ? Texts.Get("update_failed")
            : CanInstall ? Texts.Get("update_text", Application.version, Mathf.CeilToInt(release.Size / 1e6f))
            : Texts.Get("update_text_page", Application.version);

        progress.SetActive(stage == Stage.Loading);
        progressBar.anchorMax = new Vector2(Mathf.Max(0.02f, loaded), 1);
        actionButton.gameObject.SetActive(stage != Stage.Loading);
        laterText.text = Texts.Get(stage == Stage.Loading ? "update_close" : "update_later");
        actionText.text = Texts.Get(stage == Stage.Ready ? "update_restart" : stage == Stage.Available && CanInstall ? "update_open" : "update_page");
    }

    private void Act()
    {
        if (stage == Stage.Ready)
        {
            Close();
            excelLoader.CloseApp(StartReplacing);
        }
        else if (stage == Stage.Available && CanInstall) StartCoroutine(Download());
        else
        {
            OpenPage();
            Close();
        }
    }

    // --- Looking for a new version ---

    /// <summary>Says nothing when it does not work: without internet the app is as good as before.</summary>
    private IEnumerator Check()
    {
        using (var request = UnityWebRequest.Get(latest))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success || !SavedSettings.CheckForUpdates) yield break;

            release = Read(request.downloadHandler.text);
            if (release != null && Release.IsNewer(release.Version, Application.version)) Show(Stage.Available);
        }
    }

    private static Release Read(string json)
    {
        ReleaseData data;
        try { data = JsonUtility.FromJson<ReleaseData>(json); }
        catch (ArgumentException) { return null; }
        if (data == null || !Release.TryReadTag(data.tag_name, out string version)) return null;

        var found = new Release { Version = version, Page = Site + "tag/" + data.tag_name };
        var package = data.assets?.FirstOrDefault(asset => asset.name == PackageName);
        if (package != null) found.SetPackage(package.browser_download_url, package.digest, package.size, downloads);
        return found;
    }

    // --- Installing it ---

    private IEnumerator Download()
    {
        loaded = 0;
        Show(Stage.Loading);

        var preparing = Task.Run(installation.TryPrepare);
        while (!preparing.IsCompleted) yield return null;
        if (!preparing.Result)
        {
            installation = null; // no permission for this folder, so only the page is left
            Show(Stage.Available);
            yield break;
        }

        using (var request = UnityWebRequest.Get(release.PackageUrl))
        {
            request.downloadHandler = new DownloadHandlerFile(installation.Package) { removeFileOnAbort = true };
            request.SendWebRequest();
            while (!request.isDone)
            {
                loaded = Mathf.Clamp01(request.downloadedBytes / (float)release.Size);
                Show(Stage.Loading);
                yield return new WaitForSecondsRealtime(0.2f);
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                Fail(request.error);
                yield break;
            }
        }

        var unpacking = Task.Run(() => installation.Unpack(release.Sha256, Program));
        while (!unpacking.IsCompleted) yield return null;
        if (unpacking.IsFaulted) Fail(unpacking.Exception.InnerException.Message);
        else Show(Stage.Ready);
    }

    private void Fail(string reason)
    {
        Debug.LogWarning($"[Update] {reason}");
        _ = Task.Run(TidyUp);
        Show(Stage.Failed);
    }

    /// <summary>Starts the new version from where it was unpacked. It waits for this one to close.</summary>
    private void StartReplacing()
    {
        string folder = Path.GetDirectoryName(Application.dataPath);
        string log = Path.Combine(Path.GetTempPath(), "Speak2Sheet-update.log");
        Run(installation.NewVersion, folder, $"-batchmode -nographics {Finish} \"{folder}\" {Process.GetCurrentProcess().Id} -logFile \"{log}\"");
    }

    private static void Run(string folder, string workingFolder, string arguments)
        => Process.Start(new ProcessStartInfo(Path.Combine(folder, Program), arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = workingFolder
        })?.Dispose();

    /// <summary>In the new version, before anything else of it starts.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    private static void FinishUpdate()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(arguments, Finish);
        if (Application.isEditor || at < 0 || at + 2 >= arguments.Length || !int.TryParse(arguments[at + 2], out int oldApp)) return;

        string folder = arguments[at + 1], result = Failed;
        try
        {
            try
            {
                using (var process = Process.GetProcessById(oldApp)) process.WaitForExit(60000);
            }
            catch (ArgumentException) { } // has closed already

            new Installation(folder).Replace();
            result = Updated;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        Run(folder, folder, result);
        Process.GetCurrentProcess().Kill(); // nothing of the app itself has to start here
    }
}
