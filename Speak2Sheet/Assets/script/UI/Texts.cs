using UnityEngine.Localization.Settings;

/// <summary>Messages from the SpeechToTextUI table in the current interface language.</summary>
public static class Texts
{
    public static string Get(string key, params object[] args)
    {
        var entry = LocalizationSettings.StringDatabase.GetTable("SpeechToTextUI")?.GetEntry(key);
        string text = entry != null ? entry.GetLocalizedString() : key;
        return args != null && args.Length > 0 ? string.Format(text, args) : text;
    }
}
