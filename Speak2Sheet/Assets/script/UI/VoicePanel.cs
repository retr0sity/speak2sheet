using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The green panel: what to say next, the microphone button, messages and search results.</summary>
public class VoicePanel : MonoBehaviour
{
    public enum Activity { Idle, Recording, Working }

    [SerializeField] private TMP_Text promptText;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Image[] steps; // student, grade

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
    private Activity activity;
    private float level;

    public event Action RecordClicked;

    /// <summary>Loudness of the microphone from 0 to 1, shown around the button.</summary>
    public float Level { private get; set; }

    private void Awake()
    {
        recordButton.onClick.AddListener(() => RecordClicked?.Invoke());
        resultTemplate.gameObject.SetActive(false);
        SetActivity(Activity.Idle);
    }

    private void Update()
    {
        level = Mathf.Lerp(level, activity == Activity.Recording ? Level : 0, Time.unscaledDeltaTime * 12);
        levelRing.rectTransform.localScale = Vector3.one * (1 + 0.45f * level);
        if (activity == Activity.Working)
            spinner.rectTransform.Rotate(0, 0, -300 * Time.unscaledDeltaTime);
    }

    public void SetActivity(Activity value)
    {
        activity = value;
        bool recording = value == Activity.Recording;
        recordButton.interactable = value != Activity.Working;
        recordButton.image.color = recording ? Theme.Recording : Theme.Mint;
        recordIcon.sprite = recording ? stopSprite : microphoneSprite;
        recordIcon.color = recording ? Color.white : Theme.Forest;
        var ring = recording ? Theme.Recording : Theme.Mint;
        ring.a = 0.22f;
        levelRing.color = ring;
        spinner.enabled = value == Activity.Working;
    }

    public void ShowPrompt(string prompt, string hint, int step)
    {
        promptText.text = prompt;
        hintText.text = hint;
        for (int i = 0; i < steps.Length; i++)
            steps[i].color = i <= step ? Theme.Mint : Theme.ForestLight;
    }

    public void ShowStatus(string text, bool isError)
    {
        statusText.text = text;
        statusText.color = isError ? Theme.ErrorOnForest : Theme.CreamSoft;
    }

    public void ClearResults()
    {
        foreach (var result in shown) Destroy(result.gameObject);
        shown.Clear();
    }

    public void AddResult(int row, string studentName, string id, string grade, Action<int> chosen)
    {
        var result = Instantiate(resultTemplate, results.content);
        result.gameObject.SetActive(true);
        result.Show(row, studentName, id, grade, chosen);
        shown.Add(result);
        results.verticalNormalizedPosition = 1;
    }

    public void MarkChosen(int row)
    {
        foreach (var result in shown) result.SetChosen(result.Row == row);
    }
}
