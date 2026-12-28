using System;
using System.Runtime.InteropServices;
using SimpleFileBrowser;
using UnityEngine;

/// <summary>Chooses the light or the dark look, by hand or like the rest of the computer.</summary>
[DefaultExecutionOrder(-100)] // before anything is drawn in the other look
public class Appearance : MonoBehaviour
{
    [SerializeField] private SegmentedControl looks; // in the order of Look
    [SerializeField] private UISkin lightFilePicker;
    [SerializeField] private UISkin darkFilePicker;

    public enum Look { Automatic, Light, Dark }

    private void Awake()
    {
        looks.Changed += Choose;
        Theme.Changed += ShowOutside;
        looks.Show((int)SavedSettings.Look);
        Follow();
        ShowOutside();
    }

    private void OnDestroy()
    {
        Theme.Changed -= ShowOutside;
        if (looks != null) looks.Changed -= Choose;
    }

    // The computer's own setting may have changed meanwhile
    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) return;
        Follow();
        ShowTitleBar();
    }

    private static void Choose(int index)
    {
        SavedSettings.Look = (Look)index;
        Follow();
    }

    private static void Follow()
        => Theme.IsDark = SavedSettings.Look == Look.Dark || SavedSettings.Look == Look.Automatic && IsComputerDark();

    /// <summary>What the interface components do not reach.</summary>
    private void ShowOutside()
    {
        FileBrowser.Skin = Theme.IsDark ? darkFilePicker : lightFilePicker;
        ShowTitleBar();
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    private const int DarkTitleBar = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE

    private static void ShowTitleBar()
    {
        try
        {
            int on = Theme.IsDark ? 1 : 0;
            DwmSetWindowAttribute(GetActiveWindow(), DarkTitleBar, ref on, sizeof(int));
        }
        catch (Exception)
        {
            // Older Windows: the title bar stays as it is
        }
    }

    private static bool IsComputerDark()
    {
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        var currentUser = new IntPtr(unchecked((int)0x80000001));
        const int asNumber = 0x10; // RRF_RT_REG_DWORD
        int size = sizeof(int);
        return RegGetValue(currentUser, key, "AppsUseLightTheme", asNumber, IntPtr.Zero, out int light, ref size) == 0 && light == 0;
    }

    [DllImport("user32")] private static extern IntPtr GetActiveWindow();
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int RegGetValue(IntPtr root, string key, string name, int flags, IntPtr type, out int value, ref int size);
#else
    private static void ShowTitleBar() { }

    private static bool IsComputerDark() => false; // no common way to ask on Linux
#endif
}
