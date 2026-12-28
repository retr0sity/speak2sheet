using UnityEngine;

/// <summary>Colours of the interface, taken from the logo.</summary>
public static class Theme
{
    public static readonly Color Page = Hex(0xF3F6F4);
    public static readonly Color Card = Hex(0xFFFFFF);
    public static readonly Color Line = Hex(0xE3E9E5);
    public static readonly Color Ink = Hex(0x14231B);
    public static readonly Color InkSoft = Hex(0x5D6E65);
    public static readonly Color Green = Hex(0x1E7A46);
    public static readonly Color Mint = Hex(0x4BD084);
    public static readonly Color MintSoft = Hex(0xEEF9F2);
    public static readonly Color MintMedium = Hex(0xD3F1DF);
    public static readonly Color Forest = Hex(0x0F2E1F);
    public static readonly Color ForestLight = Hex(0x1B4630);
    public static readonly Color Cream = Hex(0xF5F5EC);
    public static readonly Color CreamSoft = Hex(0xA9C2B3);
    public static readonly Color Recording = Hex(0xF0655B);
    public static readonly Color ErrorOnForest = Hex(0xFFA99F);

    private static Color Hex(int rgb)
        => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
}
