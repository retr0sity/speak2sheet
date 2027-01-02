using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>Chooses the interface language.</summary>
public class LanguageToggle : MonoBehaviour
{
    [SerializeField] private SegmentedControl languages; // in the order of Codes

    private static readonly string[] Codes = { "el", "en" };
    private const string PREF_KEY = "SelectedLanguage";

    private void Awake()
    {
        string saved = PlayerPrefs.GetString(PREF_KEY, Application.systemLanguage == SystemLanguage.Greek ? "el" : "en");
        SetLocale(saved);
        languages.Show(System.Array.IndexOf(Codes, saved));
        languages.Changed += OnChanged;
    }

    private void OnDestroy()
    {
        if (languages != null) languages.Changed -= OnChanged;
    }

    private static void OnChanged(int index)
    {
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
