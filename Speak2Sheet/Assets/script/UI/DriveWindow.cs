using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// Google Drive in the app: asks where a gradebook is, opens it, uploads grades in the background and says how that
/// is going. Grading never waits for it. Without google-client.json in StreamingAssets all of this stays hidden.
/// </summary>
public class DriveWindow : MonoBehaviour
{
    // Not constant, so that a test can use a stand-in for Google
    private static GoogleAddresses addresses = new GoogleAddresses();
    private static Action<string> showPage = Application.OpenURL;
    private static string client; // the content of google-client.json

    private const float PauseBeforeUpload = 3, FirstRetry = 15, LongestRetry = 300, TimeToClose = 10; // seconds

    [SerializeField] private ExcelLoader excelLoader;
    [SerializeField] private SpeechToTextManager speech;

    [Header("Window")]
    [SerializeField] private GameObject window;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text infoText;
    [SerializeField] private Button[] buttons; // from the main one on the right to the one that leaves
    [SerializeField] private TMP_Text[] buttonTexts;

    [Header("Settings")]
    [SerializeField] private GameObject accountRow;
    [SerializeField] private TMP_Text accountText;
    [SerializeField] private Button disconnectButton;

    private CloudFiles cloud;
    private CloudCopy open;              // the gradebook on screen, if it is from Google Drive
    private CancellationTokenSource waiting; // for the browser
    private Action refreshTexts;         // shows the window again in another language
    private string note;                 // about the upload, next to the file name

    private bool uploading, uploadAgain, needsDecision;
    private float uploadAt = float.PositiveInfinity, retryAfter = FirstRetry;
    private bool readyToQuit, closing;

    public bool IsOpen => window.activeSelf;
    public bool IsAvailable => cloud != null;

    private void Awake()
    {
        window.SetActive(false);
        disconnectButton.onClick.AddListener(Disconnect);
        excelLoader.Saved += OnSaved;
        excelLoader.Loaded += OnLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Application.wantsToQuit += OnWantsToQuit;

        try
        {
            string file = Path.Combine(Application.streamingAssetsPath, "google-client.json");
            client ??= File.Exists(file) ? File.ReadAllText(file) : null;
            if (client != null)
                cloud = new CloudFiles(System.Text.Encoding.UTF8.GetBytes(client), addresses, Path.Combine(Application.persistentDataPath, "Google Drive"));
        }
        catch (Exception e) { Debug.LogError($"[Drive] {e.Message}"); }
        ShowAccount();
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(5); // the start belongs to the speech model
        if (cloud != null && cloud.Accounts().Count > 0) _ = Quietly(() => cloud.UploadAll(open));
    }

    private void OnDestroy()
    {
        waiting?.Cancel();
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        Application.wantsToQuit -= OnWantsToQuit;
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup >= uploadAt && !uploading) _ = Upload();
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) buttons[buttons.Length - 1].onClick.Invoke();
    }

    // --- The window ---

    /// <param name="choices">Texts and actions of the buttons, the one that leaves last.</param>
    private void Show(string title, string text, params (string text, Action action)[] choices)
    {
        refreshTexts = () => Show(title, text, choices);
        window.SetActive(true);
        titleText.text = Texts.Get(title);
        infoText.text = Texts.Get(text);
        for (int i = 0; i < buttons.Length; i++)
        {
            // The last choice always has the last button, and others start at the first
            int choice = i == buttons.Length - 1 ? choices.Length - 1 : i < choices.Length - 1 ? i : -1;
            buttons[i].gameObject.SetActive(choice >= 0);
            if (choice < 0) continue;
            var action = choices[choice].action;
            buttonTexts[i].text = Texts.Get(choices[choice].text);
            buttons[i].onClick.RemoveAllListeners();
            buttons[i].onClick.AddListener(() =>
            {
                Hide();
                action?.Invoke();
            });
        }
    }

    private void Hide()
    {
        window.SetActive(false);
        refreshTexts = null;
    }

    private void OnLocaleChanged(Locale locale)
    {
        refreshTexts?.Invoke();
        SetNote(note);
    }

    private void SetNote(string key)
    {
        note = key;
        excelLoader.SetNote(open == null || key == null ? "" : Texts.Get(key));
    }

    private void ShowAccount()
    {
        var accounts = cloud?.Accounts();
        accountRow.SetActive(accounts?.Count > 0);
        if (accounts?.Count > 0) accountText.text = string.Join(", ", accounts);
    }

    // --- Opening ---

    /// <summary>Asks where the gradebook is.</summary>
    public void AskWhere(Action openFromComputer)
        => Show("cloud_choose_title", "cloud_choose_text", ("cloud_computer", openFromComputer), ("cloud_google", () => ChooseFile(openFromComputer)), ("cloud_cancel", null));

    private async void ChooseFile(Action openFromComputer)
    {
        await InBrowser(async cancel =>
        {
            var copy = await cloud.Choose(showPage, Texts.Get("cloud_browser_done"), () => OnMainThread(() => Show("cloud_browser_title", "cloud_loading", ("cloud_cancel", CancelWaiting))), cancel);
            if (cancel.IsCancellationRequested) return;
            ShowAccount();
            if (copy == null) Hide(); // the user left the page without a choice
            else await Open(copy, cancel);
        }, () => ChooseFile(openFromComputer), openFromComputer);
    }

    /// <summary>Opens a copy of a file from Google Drive, with the newest version if there is internet.</summary>
    /// <returns>False for ordinary files.</returns>
    public bool TryOpen(string path)
    {
        var copy = cloud?.Find(path);
        if (copy == null) return false;
        waiting?.Cancel();
        waiting = new CancellationTokenSource();
        _ = Open(copy, waiting.Token);
        return true;
    }

    private async Task Open(CloudCopy copy, CancellationToken cancel)
    {
        Show("cloud_choose_title", "cloud_loading", ("cloud_cancel", CancelWaiting));
        DriveException problem = null;
        try { await cloud.Refresh(copy); }
        catch (DriveException e) { problem = e; }
        catch (Exception e) { problem = new DriveException(DriveProblem.Offline, e.Message, e); }
        if (this == null || cancel.IsCancellationRequested) return;

        Hide();
        var before = open;
        open = copy;
        excelLoader.Load(copy.FilePath); // without internet this is the version of last time
        if (excelLoader.FilePath != copy.FilePath)
        {
            open = before;
            return;
        }
        if (before != null && before.FilePath != copy.FilePath) FinishUpload();
        if (problem != null) Report(problem, onPurpose: true);
        else SetNote("cloud_saved");
    }

    private void CancelWaiting() => waiting?.Cancel();

    private void OnLoaded()
    {
        if (open != null && excelLoader.FilePath == open.FilePath)
        {
            needsDecision = uploadAgain = false;
            retryAfter = FirstRetry;
            uploadAt = float.PositiveInfinity;
            return;
        }
        if (open == null) return;
        open = null;
        uploadAt = float.PositiveInfinity;
        SetNote(null);
        FinishUpload();
    }

    /// <summary>What still waits in a gradebook that was open before goes on without it.</summary>
    private void FinishUpload()
    {
        var now = open;
        _ = Quietly(() => cloud.UploadAll(now));
    }

    /// <summary>Something for which the user has to go to the browser and come back.</summary>
    private async Task InBrowser(Func<CancellationToken, Task> work, Action retry, Action openFromComputer = null)
    {
        waiting?.Cancel();
        var stop = waiting = new CancellationTokenSource();
        Show("cloud_browser_title", "cloud_browser_text", ("cloud_cancel", CancelWaiting));
        try
        {
            await work(stop.Token);
        }
        catch (Exception e)
        {
            if (this == null || stop.IsCancellationRequested) return;
            Debug.LogWarning($"[Drive] {e.Message}");
            var problem = (e as DriveException)?.Problem ?? DriveProblem.Offline;
            var leave = ("cloud_cancel", (Action)null);
            if (openFromComputer != null) Show(TitleOf(problem), TextOf(problem), ("cloud_retry", retry), ("cloud_computer", openFromComputer), leave);
            else Show(TitleOf(problem), TextOf(problem), ("cloud_retry", retry), leave);
        }
    }

    private SynchronizationContext mainThread;
    private void OnEnable() => mainThread = SynchronizationContext.Current;
    private void OnMainThread(Action action) => mainThread.Post(_ => { if (this != null && !waiting.IsCancellationRequested) action(); }, null);

    private static string TitleOf(DriveProblem problem) => problem == DriveProblem.Offline ? "cloud_offline_title" : "cloud_failed_title";

    private static string TextOf(DriveProblem problem)
    {
        switch (problem)
        {
            case DriveProblem.Offline: return "cloud_offline_text";
            case DriveProblem.SignIn: return "cloud_signin_failed";
            case DriveProblem.Gone: return "cloud_gone";
            case DriveProblem.Unsupported: return "load_invalid";
            case DriveProblem.TooLarge: return "cloud_too_large";
            default: return "cloud_refused";
        }
    }

    // --- Uploading ---

    /// <param name="onPurpose">Whether the user asked for it, instead of auto-save.</param>
    private void OnSaved(bool onPurpose)
    {
        if (open == null) return;
        if (needsDecision && !onPurpose) return; // asked already; saving on purpose asks again
        needsDecision = false;
        if (uploading) uploadAgain = true;
        else if (onPurpose) _ = Upload(onPurpose: true);
        else
        {
            // Grades often come one after the other
            if (float.IsPositiveInfinity(uploadAt) || note != "cloud_offline") uploadAt = Time.realtimeSinceStartup + PauseBeforeUpload;
            if (note != "cloud_offline") SetNote("cloud_saving");
        }
    }

    private async Task Upload(bool replace = false, bool onPurpose = false)
    {
        var copy = open;
        uploadAt = float.PositiveInfinity;
        if (copy == null) return;
        uploading = true;
        uploadAgain = false;
        if (note != "cloud_offline") SetNote("cloud_saving");
        try
        {
            bool othersChanged = await cloud.Upload(copy, replace);
            if (this == null || open != copy) return;
            retryAfter = FirstRetry;
            needsDecision = false;
            SetNote(othersChanged ? "cloud_others" : "cloud_saved");
        }
        catch (Exception e)
        {
            if (this == null || open != copy) return;
            Report(e as DriveException ?? new DriveException(DriveProblem.Offline, e.Message, e), onPurpose);
        }
        finally
        {
            uploading = false;
            if (uploadAgain && !needsDecision && float.IsPositiveInfinity(uploadAt)) uploadAt = Time.realtimeSinceStartup;
        }
    }

    /// <summary>What went wrong with the open file. The grades are safe on this computer in every case.</summary>
    private void Report(DriveException e, bool onPurpose)
    {
        Debug.LogWarning($"[Drive] {e.Message}");
        if (e.Problem == DriveProblem.Offline)
        {
            SetNote("cloud_offline");
            uploadAt = Time.realtimeSinceStartup + retryAfter;
            retryAfter = Mathf.Min(retryAfter * 2, LongestRetry);
            if (onPurpose) speech.Announce("cloud_offline_saved");
            return;
        }

        needsDecision = true;
        SetNote("cloud_not_uploaded");
        (string, Action) later = ("cloud_later", null), separately = ("cloud_separately", UploadSeparately);
        if (e.Problem == DriveProblem.SignIn) Show("cloud_signin_title", "cloud_signin_text", ("cloud_connect", ConnectAgain), later);
        else if (e.Problem == DriveProblem.SameCells) Show("cloud_conflict_title", "cloud_same_cells", ("cloud_mine", () => _ = Upload(replace: true)), separately, later);
        else if (e.Problem == DriveProblem.OtherLayout) Show("cloud_conflict_title", "cloud_other_layout", separately, later);
        else Show("cloud_failed_title", TextOf(e.Problem), separately, later);
    }

    private async void ConnectAgain()
    {
        var copy = open;
        await InBrowser(async cancel =>
        {
            bool connected = await cloud.ConnectAgain(copy, showPage, Texts.Get("cloud_browser_done"), cancel);
            if (cancel.IsCancellationRequested) return;
            Hide();
            ShowAccount();
            if (!connected) return;
            needsDecision = false;
            _ = Upload();
        }, ConnectAgain);
    }

    private async void UploadSeparately()
    {
        var copy = open;
        SetNote("cloud_saving");
        try
        {
            await cloud.UploadSeparately(copy, $"{Path.GetFileNameWithoutExtension(copy.FilePath)} (Speak2Sheet {DateTime.Now:yyyy-MM-dd HH.mm})");
            if (this == null || open != copy) return;
            needsDecision = false;
            SetNote("cloud_saved");
            speech.Announce("cloud_separate_done");
            uploadAt = Time.realtimeSinceStartup; // for grades given meanwhile
        }
        catch (Exception e)
        {
            if (this == null || open != copy) return;
            // Trying again by itself could only go to the old file, which has the same problem as before
            Debug.LogWarning($"[Drive] {e.Message}");
            SetNote("cloud_not_uploaded");
            var problem = (e as DriveException)?.Problem ?? DriveProblem.Offline;
            if (problem == DriveProblem.SignIn) Report((DriveException)e, true);
            else Show(TitleOf(problem), TextOf(problem), ("cloud_retry", UploadSeparately), ("cloud_later", null));
        }
    }

    private static async Task Quietly(Func<Task> work)
    {
        try { await work(); }
        catch (Exception e) { Debug.LogWarning($"[Drive] {e.Message}"); }
    }

    private async void Disconnect()
    {
        disconnectButton.interactable = false;
        try
        {
            bool done = await cloud.Disconnect(open);
            if (this == null) return;
            if (done) speech.Announce("cloud_disconnected");
            else Show("cloud_failed_title", "cloud_still_waiting", ("cloud_close", null));
            if (done && open != null)
            {
                uploadAt = float.PositiveInfinity;
                needsDecision = true; // connects again only when the user saves on purpose
                SetNote("cloud_not_connected");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Drive] {e.Message}");
        }
        if (this == null) return;
        disconnectButton.interactable = true;
        ShowAccount();
    }

    // --- Closing the app ---

    /// <summary>The last grades still get a few seconds to reach Google Drive. Otherwise they are uploaded at the next start.</summary>
    private bool OnWantsToQuit()
    {
        bool waits = open != null && !needsDecision && note != "cloud_offline" && (uploading || !float.IsPositiveInfinity(uploadAt));
        if (readyToQuit || !waits || excelLoader.HasUnsavedChanges) return true;
        if (!closing) StartCoroutine(UploadAndQuit());
        return false;
    }

    private IEnumerator UploadAndQuit()
    {
        closing = true;
        Show("cloud_closing_title", "cloud_closing_text", ("cloud_close_now", Quit));
        if (!uploading) uploadAt = 0;
        float end = Time.realtimeSinceStartup + TimeToClose;
        yield return null;
        while (Time.realtimeSinceStartup < end && (uploading || uploadAgain || Time.realtimeSinceStartup >= uploadAt)) yield return null;
        closing = false;
        if (!needsDecision) Quit(); // otherwise the question is on screen
    }

    private void Quit()
    {
        readyToQuit = true;
        Application.Quit();
    }
}
