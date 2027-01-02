using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// Shows once after an update what changed: in a window when there is something new, and as a line in the voice panel
/// after a few corrections. The notes come with the app, so they need no internet connection.
/// </summary>
public class WhatsNew : MonoBehaviour
{
    private const string Page = "https://github.com/retr0sity/speak2sheet/releases/tag/v";
    private const string BeforeThisExisted = "1.6.0";
    private const float AroundNotes = 190, Highest = 800;

    [SerializeField] private SpeechToTextManager speech;
    [SerializeField] private RecoveryWindow recoveryWindow;
    [SerializeField] private SettingsPanel settings;
    [SerializeField] private Tour tour;
    [SerializeField] private TextAsset greek;
    [SerializeField] private TextAsset english;

    [Header("In the settings")]
    [SerializeField] private TMP_Text settingsText;
    [SerializeField] private Button settingsButton;

    [Header("Window")]
    [SerializeField] private GameObject window;
    [SerializeField] private RectTransform frame;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private ScrollRect notes;
    [SerializeField] private TMP_Text headingTemplate;
    [SerializeField] private TMP_Text itemTemplate;
    [SerializeField] private Button gitHubButton;
    [SerializeField] private Button okButton;

    private static string installed; // not constant, so that a test can pretend an update
    private string before; // the version whose users the window is for
    private readonly List<GameObject> lines = new List<GameObject>();

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        installed ??= Application.version;
        settingsButton.onClick.AddListener(() => Open(""));
        gitHubButton.onClick.AddListener(() => Application.OpenURL(Page + installed));
        okButton.onClick.AddListener(Close);
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Close();
    }

    private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

    private IEnumerator Start()
    {
        bool isFirst = SavedSettings.IsFirstStart;
        string last = SavedSettings.LastVersion;
        if (last == "" && !isFirst) last = BeforeThisExisted;
        ShowSettingsText();
        yield return null; // after the other messages at the start

        if (last != "" && Release.IsNewer(installed, last))
        {
            speech.Announce("updated", installed);
            bool isBig = PatchNotes.IsBigStep(last, installed);
            if (isBig && recoveryWindow.IsOpen) yield break; // one thing at a time; next start, then
            if (isBig) Open(last);
            else if (Since(last).Count > 0) speech.OfferMore("what_changed", () => Open(last));
        }
        SavedSettings.LastVersion = installed;
        if (isFirst) tour.Welcome();
    }

    private void Update()
    {
        if (IsOpen && !settings.IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    public void Close() => window.SetActive(false);

    /// <param name="since">The version used before, or "" for the notes of the installed version only.</param>
    private void Open(string since)
    {
        before = since;
        var shown = Since(since);
        if (shown.Count == 0) // nothing was written about this version
        {
            Application.OpenURL(Page + installed);
            return;
        }

        foreach (var line in lines) Destroy(line);
        lines.Clear();
        titleText.text = Texts.Get("whats_new_title", installed);
        foreach (var version in shown)
        {
            if (version.Version != installed) Add(headingTemplate, Texts.Get("whats_new_version", version.Version));
            foreach (var section in version.Sections)
            {
                Add(headingTemplate, section.Title);
                foreach (string item in section.Items) Add(itemTemplate, "•<indent=22>" + item + "</indent>");
            }
        }
        window.SetActive(true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(notes.content);
        frame.sizeDelta = new Vector2(frame.sizeDelta.x, Mathf.Min(Highest, notes.content.rect.height + AroundNotes));
        notes.verticalNormalizedPosition = 1;
    }

    private List<PatchNotes> Since(string version)
    {
        var all = PatchNotes.Read((LocalizationSettings.SelectedLocale?.Identifier.Code == "el" ? greek : english).text);
        return version == "" ? all.Where(one => one.Version == installed).ToList() : PatchNotes.Since(all, version, installed);
    }

    private void Add(TMP_Text template, string text)
    {
        var line = Instantiate(template, notes.content);
        line.text = text;
        line.gameObject.SetActive(true);
        lines.Add(line.gameObject);
    }

    private void ShowSettingsText() => settingsText.text = Texts.Get("whats_new_setting", installed);

    private void OnLocaleChanged(Locale locale)
    {
        ShowSettingsText();
        if (IsOpen) Open(before);
    }
}
