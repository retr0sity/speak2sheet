using System;
using System.Collections.Generic;
using System.Linq;
using SimpleFileBrowser;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Asks for a file, with the picker in the interface language.</summary>
public static class FilePicker
{
    // The picker's own English labels and our texts for them
    private static readonly Dictionary<string, string> Keys = new Dictionary<string, string>
    {
        { "Cancel", "pick_cancel" },
        { "Show hidden files", "pick_hidden" },
        { "Search...", "pick_search" },
        { "Filename", "pick_name" }
    };
    private static readonly Dictionary<TMP_Text, string> labels = new Dictionary<TMP_Text, string>();

    public static void Open(string titleKey, string fileType, string[] extensions, Action<string> picked)
    {
        FileBrowser.SetFilters(true, new FileBrowser.Filter(fileType, extensions));
        FileBrowser.SetDefaultFilter(extensions.Last());
        FileBrowser.ShowLoadDialog(paths => picked(paths[0]), null, FileBrowser.PickMode.Files, false, null, null,
            Texts.Get(titleKey), Texts.Get("pick_ok"));
        Translate();
    }

    private static void Translate()
    {
        var browser = UnityEngine.Object.FindFirstObjectByType<FileBrowser>();
        if (browser == null) return;

        // Only fixed labels, never the names of files
        var candidates = browser.GetComponentsInChildren<TMP_InputField>(true).Select(field => field.placeholder as TMP_Text)
            .Concat(browser.GetComponentsInChildren<Button>(true).Select(button => button.GetComponentInChildren<TMP_Text>(true)))
            .Concat(browser.GetComponentsInChildren<Toggle>(true).Select(toggle => toggle.GetComponentInChildren<TMP_Text>(true)));
        foreach (var label in candidates)
            if (label != null && Keys.TryGetValue(label.text, out string key))
                labels[label] = key;

        foreach (var pair in labels)
            if (pair.Key != null) pair.Key.text = Texts.Get(pair.Value);
    }
}
