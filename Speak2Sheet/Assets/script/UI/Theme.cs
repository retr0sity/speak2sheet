using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What a colour is used for. The scene stores the numbers, so new ones go at the end.</summary>
public enum Tone
{
    Page, Card, Raised, Line, Scrollbar,
    Ink, InkSoft,
    Green, GreenInk, // behind white text, and as text or an icon itself
    Mint, MintSoft, MintMedium, Flash,
    Forest, ForestLight, Cream, CreamSoft, Recording, ErrorOnForest, // the voice panel, the same in both looks
    Shade, Edge // behind and around a window
}

/// <summary>Colours of the interface, taken from the logo, in a light and a dark look.</summary>
public static class Theme
{
    private static readonly Dictionary<Tone, (Color light, Color dark)> Colors = new Dictionary<Tone, (Color, Color)>
    {
        { Tone.Page, (Hex(0xF3F6F4), Hex(0x0C1410)) },
        { Tone.Card, (Hex(0xFFFFFF), Hex(0x16211B)) },
        { Tone.Raised, (Hex(0xFFFFFF), Hex(0x2B3F34)) },
        { Tone.Line, (Hex(0xE3E9E5), Hex(0x28382F)) },
        { Tone.Scrollbar, (Hex(0xBFCFC4), Hex(0x43574B)) },
        { Tone.Ink, (Hex(0x14231B), Hex(0xE6EEE9)) },
        { Tone.InkSoft, (Hex(0x5D6E65), Hex(0x9AADA2)) },
        { Tone.Green, (Hex(0x1E7A46), Hex(0x1F8049)) },
        { Tone.GreenInk, (Hex(0x1E7A46), Hex(0x5BD690)) },
        { Tone.Mint, Both(0x4BD084) },
        { Tone.MintSoft, (Hex(0xEEF9F2), Hex(0x1A3225)) },
        { Tone.MintMedium, (Hex(0xD3F1DF), Hex(0x23462F)) },
        { Tone.Flash, (Hex(0x4BD084), Hex(0x24724A)) },
        { Tone.Forest, Both(0x0F2E1F) },
        { Tone.ForestLight, Both(0x1B4630) },
        { Tone.Cream, Both(0xF5F5EC) },
        { Tone.CreamSoft, Both(0xA9C2B3) },
        { Tone.Recording, Both(0xF0655B) },
        { Tone.ErrorOnForest, Both(0xFFA99F) },
        { Tone.Shade, (new Color(0.04f, 0.12f, 0.08f, 0.55f), new Color(0, 0, 0, 0.65f)) },
        { Tone.Edge, (Hex(0xFFFFFF), Hex(0x3A4F43)) }
    };

    private static bool isDark;

    /// <summary>Raised after the look changed.</summary>
    public static event Action Changed;

    public static bool IsDark
    {
        get => isDark;
        set
        {
            if (isDark == value) return;
            isDark = value;
            Changed?.Invoke();
        }
    }

    public static Color Get(Tone tone) => isDark ? Colors[tone].dark : Colors[tone].light;

    private static (Color, Color) Both(int rgb) => (Hex(rgb), Hex(rgb));

    private static Color Hex(int rgb)
        => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
}
