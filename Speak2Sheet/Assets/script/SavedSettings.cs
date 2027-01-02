using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Settings kept between runs, stored in Unity's PlayerPrefs.</summary>
public static class SavedSettings
{
    public static bool AutoSave(bool fallback) => PlayerPrefs.GetInt("AutoSave", fallback ? 1 : 0) == 1;
    public static void SetAutoSave(bool on) => Keep("AutoSave", on ? 1 : 0);

    public static bool HandsFree
    {
        get => PlayerPrefs.GetInt("HandsFree", 1) == 1;
        set => Keep("HandsFree", value ? 1 : 0);
    }

    public static bool Sounds
    {
        get => PlayerPrefs.GetInt("Sounds", 1) == 1;
        set => Keep("Sounds", value ? 1 : 0);
    }

    public static bool CheckForUpdates
    {
        get => PlayerPrefs.GetInt("CheckForUpdates", 1) == 1;
        set => Keep("CheckForUpdates", value ? 1 : 0);
    }

    public static Appearance.Look Look
    {
        get => (Appearance.Look)Mathf.Clamp(PlayerPrefs.GetInt("Look", 0), 0, 2);
        set => Keep("Look", (int)value);
    }

    /// <summary>0 is normal, 2 the largest.</summary>
    public static int TextSize
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("TextSize", 0), 0, 2);
        set => Keep("TextSize", value);
    }

    /// <summary>How long a silence ends a sentence: 0 is short, 1 normal, 2 long.</summary>
    public static int Pause
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("Pause", 1), 0, 2);
        set => Keep("Pause", value);
    }

    /// <summary>The gradebook opened last, offered when the app starts.</summary>
    public static string LastFile
    {
        get => PlayerPrefs.GetString("LastFile", "");
        set => Keep("LastFile", value);
    }

    /// <summary>The version that ran last, or "" if none has noted it yet.</summary>
    public static string LastVersion
    {
        get => PlayerPrefs.GetString("LastVersion", "");
        set => Keep("LastVersion", value);
    }

    /// <summary>Whether nobody has used the app on this computer yet.</summary>
    public static bool IsFirstStart
        => LastVersion == "" && !PlayerPrefs.HasKey("LastFile") && !System.Environment.GetCommandLineArgs().Contains(Updater.Updated);

    public static string ModelPath
    {
        get => PlayerPrefs.GetString("ModelPath", "");
        set => Keep("ModelPath", value);
    }

    public static List<int> DisplayedColumns(List<int> fallback) => ReadList("DisplayedColumns") ?? fallback;
    public static void SetDisplayedColumns(List<int> columns) => WriteList("DisplayedColumns", columns);

    /// <summary>
    /// ID, name and grade column chosen by hand for one file, or null. They win over detection,
    /// otherwise a correction would have to be repeated every time the file is opened.
    /// </summary>
    public static List<int> ColumnsFor(string filePath)
    {
        var columns = ReadList(FileKey(filePath));
        return columns?.Count == 3 ? columns : null;
    }

    public static void SetColumnsFor(string filePath, int id, int name, int grade)
        => WriteList(FileKey(filePath), new List<int> { id, name, grade });

    // Unity itself only writes them when the app closes properly
    private static void Keep(string key, int value)
    {
        PlayerPrefs.SetInt(key, value);
        PlayerPrefs.Save();
    }

    private static void Keep(string key, string value)
    {
        PlayerPrefs.SetString(key, value);
        PlayerPrefs.Save();
    }

    private static List<int> ReadList(string key)
    {
        string text = PlayerPrefs.GetString(key, "");
        if (text == "") return null;
        var values = new List<int>();
        foreach (string part in text.Split(','))
        {
            if (!int.TryParse(part, out int value) || value < 0) return null;
            values.Add(value);
        }
        return values;
    }

    private static void WriteList(string key, IEnumerable<int> values)
        => Keep(key, string.Join(",", values));

    /// <summary>A stable hash (FNV-1a), so that file names are not written to the registry.</summary>
    private static string FileKey(string filePath)
        => "Columns." + System.IO.Path.GetFullPath(filePath).ToUpperInvariant()
            .Aggregate(14695981039346656037UL, (hash, c) => unchecked((hash ^ c) * 1099511628211UL)).ToString("x");
}
