using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>Chooses the interface language.</summary>
public class LanguageToggle : MonoBehaviour
{
    [SerializeField] private SegmentedControl languages; // in the order of Codes
    [SerializeField] private SegmentedControl welcomeLanguages; // the same choice in the welcome window

    private static readonly string[] Codes = { "el", "en" };
    private const string PREF_KEY = "SelectedLanguage";

    public static string Current => PlayerPrefs.GetString(PREF_KEY, Application.systemLanguage == SystemLanguage.Greek ? "el" : "en");

    private void Awake()
    {
        SetLocale(Current);
        foreach (var control in new[] { languages, welcomeLanguages })
        {
            control.Show(System.Array.IndexOf(Codes, Current));
            control.Changed += OnChanged;
        }
    }

    private void OnDestroy()
    {
        if (languages != null) languages.Changed -= OnChanged;
        if (welcomeLanguages != null) welcomeLanguages.Changed -= OnChanged;
    }

    private void OnChanged(int index)
    {
        languages.Show(index);
        welcomeLanguages.Show(index);
        PlayerPrefs.SetString(PREF_KEY, Codes[index]);
        PlayerPrefs.Save();
        SetLocale(Codes[index]);
    }

    private static void SetLocale(string code)
    {
        var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
        if (locale != null) LocalizationSettings.SelectedLocale = locale;
    }
}
