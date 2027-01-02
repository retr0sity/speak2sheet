using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The green panel: what to say next, the microphone button, messages and search results.</summary>
public class VoicePanel : MonoBehaviour
{
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button moreButton; // below a message that has more to it
    [SerializeField] private TMP_Text moreText;
    [SerializeField] private TMP_Text gradeText; // the grade that was just written, large enough for a glance
    [SerializeField] private TMP_Text gradedText; // and whose it is
    [SerializeField] private Image[] steps; // student, grade

    [SerializeField] private GameObject tips; // what can be said, shown while there are no results

    [Header("Microphone")]
    [SerializeField] private Button recordButton;
    [SerializeField] private Image recordIcon;
    [SerializeField] private Image levelRing;
    [SerializeField] private Image spinner;
    [SerializeField] private Sprite microphoneSprite;
    [SerializeField] private Sprite stopSprite;

    [Header("Results")]
    [SerializeField] private ScrollRect results;
    [SerializeField] private StudentResult resultTemplate;

    private readonly List<StudentResult> shown = new List<StudentResult>();
    private bool isListening, isBusy;
    private Action more;
    private float level;

    // In a low panel the microphone shrinks, so that the results below it still have room
    private const float Low = 800, SmallMicrophone = 0.6f, MicrophoneUp = 55, BelowUp = 92;
    private bool isLow;
    private float microphoneScale = 1, tipsHeight;

    public event Action RecordClicked;

    /// <summary>Whether something in the panel moves at the moment.</summary>
    public bool IsMoving => isBusy || level > 0.02f;

    /// <summary>Loudness of the microphone from 0 to 1, shown around the button.</summary>
    public float Level { private get; set; }

    private void Awake()
    {
        recordButton.onClick.AddListener(() => RecordClicked?.Invoke());
        moreButton.onClick.AddListener(() => more?.Invoke());
        resultTemplate.gameObject.SetActive(false);
        SetListening(false);
        SetBusy(false);
    }

    private void Update()
    {
        level = Mathf.Lerp(level, isListening ? Level : 0, Time.unscaledDeltaTime * 12);
        levelRing.rectTransform.localScale = Vector3.one * (microphoneScale * (1 + 0.45f * level));
        if (isBusy)
            spinner.rectTransform.Rotate(0, 0, -300 * Time.unscaledDeltaTime);
    }

    private void LateUpdate()
    {
        var panel = (RectTransform)transform;
        if (isLow != panel.rect.height < Low)
        {
            isLow = !isLow;
            microphoneScale = isLow ? SmallMicrophone : 1;
            foreach (var part in new[] { levelRing.rectTransform, spinner.rectTransform, (RectTransform)recordButton.transform })
            {
                part.localScale = Vector3.one * microphoneScale;
                part.anchoredPosition += new Vector2(0, isLow ? MicrophoneUp : -MicrophoneUp);
            }
            var up = new Vector2(0, isLow ? BelowUp : -BelowUp);
            foreach (var text in new[] { statusText, gradeText, gradedText }) text.rectTransform.anchoredPosition += up;
            ((RectTransform)results.transform).offsetMax += up;
            ((RectTransform)tips.transform).offsetMax += up;
        }

        // No half lines: a tip that does not fit is left out
        float height = ((RectTransform)tips.transform).rect.height;
        if (Mathf.Approximately(height, tipsHeight)) return;
        tipsHeight = height;
        foreach (RectTransform tip in tips.transform) tip.gameObject.SetActive(-tip.offsetMin.y <= height);
    }

    public void SetListening(bool on)
    {
        isListening = on;
        recordButton.image.color = on ? Theme.Get(Tone.Recording) : Theme.Get(Tone.Mint);
        recordIcon.sprite = on ? stopSprite : microphoneSprite;
        recordIcon.color = on ? Color.white : Theme.Get(Tone.Forest);
        var ring = on ? Theme.Get(Tone.Recording) : Theme.Get(Tone.Mint);
        ring.a = 0.22f;
        levelRing.color = ring;
    }

    /// <summary>Shows that speech is being recognised, which can happen while listening goes on.</summary>
    public void SetBusy(bool on)
    {
        isBusy = on;
        spinner.enabled = on;
    }

    public void ShowPrompt(string prompt, string hint, int step)
    {
        promptText.text = prompt;
        hintText.text = hint;
        for (int i = 0; i < steps.Length; i++)
            steps[i].color = i <= step ? Theme.Get(Tone.Mint) : Theme.Get(Tone.ForestLight);
    }

    public void ShowStatus(string text, bool isError)
    {
        statusText.enabled = true;
        moreButton.gameObject.SetActive(false);
        gradeText.text = gradedText.text = "";
        statusText.text = text;
        statusText.color = isError ? Theme.Get(Tone.ErrorOnForest) : Theme.Get(Tone.CreamSoft);
    }

    /// <summary>Adds a button to the current message.</summary>
    public void ShowMore(string text, Action clicked)
    {
        more = clicked;
        moreText.text = text;
        moreButton.gameObject.SetActive(true);
        ((RectTransform)moreButton.transform).anchoredPosition = new Vector2(0, -statusText.preferredHeight);
    }

    /// <summary>Shows a grade that was just written in place of a message, until the next one.</summary>
    /// <param name="check">Whether it deserves a look.</param>
    public void ShowGrade(string grade, string student, bool check)
    {
        statusText.enabled = false;
        moreButton.gameObject.SetActive(false);
        gradeText.text = grade;
        gradeText.color = check ? Theme.Get(Tone.ErrorOnForest) : Theme.Get(Tone.Mint);
        gradedText.text = student;
    }

    public void ClearResults()
    {
        foreach (var result in shown) Destroy(result.gameObject);
        shown.Clear();
        tips.SetActive(true);
    }

    public void AddResult(int student, string studentName, string id, string grade, Action<int> chosen)
    {
        var result = Instantiate(resultTemplate, results.content);
        result.gameObject.SetActive(true);
        result.Show(shown.Count + 1, student, studentName, id, grade, chosen);
        shown.Add(result);
        tips.SetActive(false);
        results.verticalNormalizedPosition = 1;
    }
}
