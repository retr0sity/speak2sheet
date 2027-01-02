using System.Collections;
using System.Linq;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Welcomes new users and lets them try the app with invented students: say a name, say the grade, take it back.
/// The steps follow what the app understood, and every one of them can also be passed without speaking.
/// </summary>
public class Tour : MonoBehaviour
{
    private const int Name = 1, GradeStep = 2, UndoStep = 3, Last = 4;
    private const float PraiseSeconds = 1.3f, Gap = 20, Edge = 12, BelowTable = 452; // the card leaves the students visible

    [SerializeField] private ExcelLoader excelLoader;
    [SerializeField] private SpeechToTextManager speech;
    [SerializeField] private SettingsPanel settings;
    [SerializeField] private Button settingsButton;

    [Header("Welcome")]
    [SerializeField] private GameObject welcome;
    [SerializeField] private Button tryButton;
    [SerializeField] private Button notNowButton;

    [Header("Steps")]
    [SerializeField] private RectTransform layer;
    [SerializeField] private RectTransform[] shades; // left, right, above, below
    [SerializeField] private RectTransform spot;     // around what the step is about
    [SerializeField] private Image spotCorners;
    [SerializeField] private RectTransform voicePanel;
    [SerializeField] private RectTransform[] tools;
    [SerializeField] private RectTransform card;
    [SerializeField] private TMP_Text stepText;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text infoText;
    [SerializeField] private GameObject quote;
    [SerializeField] private TMP_Text quoteText;
    [SerializeField] private GameObject places;
    [SerializeField] private Button skipButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button finishButton;
    [SerializeField] private TMP_Text finishText;

    private int step; // 0 when it is not running
    private string language;
    private Coroutine praise;

    /// <summary>Whether speech and the Space key are not meant for grading at the moment.</summary>
    public bool IsBusy => welcome.activeSelf || step == Last;

    private void Awake()
    {
        settingsButton.onClick.AddListener(() =>
        {
            settings.Close();
            excelLoader.AskAboutUnsaved(Begin);
        });
        tryButton.onClick.AddListener(() =>
        {
            welcome.SetActive(false);
            speech.UseLanguage(LanguageToggle.Current); // whoever reads the app in a language probably speaks it
            Begin();
        });
        notNowButton.onClick.AddListener(() => welcome.SetActive(false));
        skipButton.onClick.AddListener(End);
        nextButton.onClick.AddListener(Next);
        finishButton.onClick.AddListener(() =>
        {
            End();
            if (!excelLoader.IsLoaded) excelLoader.ShowFileDialog();
        });
        speech.Carried += OnCarried;
        welcome.SetActive(false);
        layer.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (speech != null) speech.Carried -= OnCarried;
    }

    public void Welcome() => welcome.SetActive(true);

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (welcome.activeSelf) welcome.SetActive(false);
            else if (step > 0) End();
        }
        if (step == 0) return;
        if (speech.Language != language) Begin(); // with students whose names fit that language
        else if (praise == null) ShowText();
    }

    private void LateUpdate()
    {
        if (step > 0) Place();
    }

    private void Begin()
    {
        language = speech.Language;
        speech.ListensByItself = false; // in the tour, pressing the microphone is the first thing to learn
        excelLoader.OpenPractice(Practice.Open(language), Texts.Get("practice_file"));
        layer.gameObject.SetActive(true);
        Show(Name);
    }

    private void End()
    {
        if (praise != null) StopCoroutine(praise);
        praise = null;
        step = 0;
        layer.gameObject.SetActive(false);
        excelLoader.ClosePractice();
        speech.ListensByItself = true;
    }

    // --- Steps ---

    /// <summary>Does what the step asks for, as if it had been said.</summary>
    private void Next()
    {
        if (praise != null) // has been said already
        {
            StopCoroutine(praise);
            Show(step + 1);
            return;
        }

        int from = step;
        if (from < UndoStep && speech.Student < 0) speech.Pick(Practice.Student);
        if (from > Name) speech.Hear(Practice.Words(language)[from - 1]);
        if (praise != null) StopCoroutine(praise);
        Show(from + 1);
    }

    private void OnCarried(ReplyKind kind)
    {
        if (step == 0 || praise != null) return;
        if (step < UndoStep && kind == ReplyKind.Graded) praise = StartCoroutine(Praise(UndoStep)); // perhaps name and grade at once
        else if (step == Name && kind == ReplyKind.Selected) praise = StartCoroutine(Praise(GradeStep));
        else if (step == UndoStep && kind == ReplyKind.Undo) praise = StartCoroutine(Praise(Last));
    }

    private IEnumerator Praise(int next)
    {
        quoteText.text = Texts.Get("tour_good");
        yield return new WaitForSecondsRealtime(PraiseSeconds);
        Show(next);
    }

    private void Show(int now)
    {
        praise = null;
        step = now;
        bool isLast = step == Last;
        if (isLast) speech.StopListening();
        quote.SetActive(!isLast);
        places.SetActive(isLast);
        skipButton.gameObject.SetActive(!isLast);
        nextButton.gameObject.SetActive(!isLast);
        finishButton.gameObject.SetActive(isLast);
        spotCorners.raycastTarget = isLast; // the buttons are only shown there
        ShowText();
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
    }

    private void ShowText()
    {
        stepText.text = Texts.Get("tour_step", step, Last);
        titleText.text = Texts.Get("tour_title_" + step);
        infoText.text = Texts.Get("tour_text_" + step + ((step == GradeStep || step == UndoStep) && !speech.IsListening ? "_press" : ""));
        if (step < Last) quoteText.text = language == "el" ? $"«{Practice.Words(language)[step - 1]}»" : $"“{Practice.Words(language)[step - 1]}”";
        finishText.text = Texts.Get(excelLoader.ReturnsFromPractice ? "tour_return" : "tour_finish");
    }

    // --- Layout ---

    private void Place()
    {
        bool isLast = step == Last;
        var hole = Around(isLast ? tools : new[] { voicePanel }, isLast ? 8 : 3);
        var all = layer.rect;
        Put(shades[0], all.xMin, all.yMin, hole.xMin, all.yMax);
        Put(shades[1], hole.xMax, all.yMin, all.xMax, all.yMax);
        Put(shades[2], hole.xMin, hole.yMax, hole.xMax, all.yMax);
        Put(shades[3], hole.xMin, all.yMin, hole.xMax, hole.yMin);
        Put(spot, hole.xMin, hole.yMin, hole.xMax, hole.yMax);

        float width = card.rect.width, height = card.rect.height;
        float left = isLast ? hole.xMax - width : hole.xMin - Gap - width;
        float top = isLast ? hole.yMin - Gap : all.yMax - BelowTable;
        card.anchoredPosition = new Vector2(Mathf.Max(all.xMin + Edge, left), Mathf.Max(all.yMin + Edge + height, top));
    }

    private Rect Around(RectTransform[] parts, float margin)
    {
        var corners = new Vector3[4];
        var points = parts.SelectMany(part =>
        {
            part.GetWorldCorners(corners);
            return corners.Select(corner => (Vector2)layer.InverseTransformPoint(corner)).ToArray();
        }).ToList();
        return Rect.MinMaxRect(points.Min(p => p.x) - margin, points.Min(p => p.y) - margin, points.Max(p => p.x) + margin, points.Max(p => p.y) + margin);
    }

    /// <summary>Everything here is anchored to the middle of the layer, which is also its origin.</summary>
    private static void Put(RectTransform part, float left, float bottom, float right, float top)
    {
        part.sizeDelta = new Vector2(Mathf.Max(0, right - left), Mathf.Max(0, top - bottom));
        part.anchoredPosition = new Vector2((left + right) / 2, (bottom + top) / 2);
    }
}
