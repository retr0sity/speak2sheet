using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Asks whether another language is being spoken, with a button to switch. Goes away by itself.</summary>
public class LanguageCard : MonoBehaviour
{
    private const float Seconds = 15; // to notice it while looking at an exam paper

    [SerializeField] private GameObject card;
    [SerializeField] private TMP_Text question;
    [SerializeField] private Button switchButton;
    [SerializeField] private TMP_Text switchText;

    private bool isGreek; // the language it offers
    private float hideAt;

    public event Action Accepted;

    private void Awake()
    {
        switchButton.onClick.AddListener(() =>
        {
            Hide();
            Accepted?.Invoke();
        });
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Hide();
    }

    private void OnDestroy() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

    private void Update()
    {
        if (card.activeSelf && Time.unscaledTime >= hideAt) Hide();
    }

    public void Offer(bool greek)
    {
        isGreek = greek;
        hideAt = Time.unscaledTime + Seconds;
        ShowTexts();
        card.SetActive(true);
    }

    public void Hide() => card.SetActive(false);

    private void OnLocaleChanged(Locale locale) => ShowTexts();

    private void ShowTexts()
    {
        question.text = isGreek ? Texts.Get("ask_greek") : Texts.Get("ask_english");
        switchText.text = isGreek ? Texts.Get("use_greek") : Texts.Get("use_english");
    }
}
