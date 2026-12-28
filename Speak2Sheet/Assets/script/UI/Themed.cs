using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gives a graphic its colour in the current look. Not for graphics whose colour shows a state:
/// the code that knows the state colours those.
/// </summary>
[RequireComponent(typeof(Graphic))]
public class Themed : MonoBehaviour
{
    [SerializeField] private Tone tone;

    private void OnEnable()
    {
        Theme.Changed += Apply;
        Apply();
    }

    private void OnDisable() => Theme.Changed -= Apply;

    private void Apply()
    {
        GetComponent<Graphic>().color = Theme.Get(tone);
        bool isSurface = tone == Tone.Page || tone == Tone.Card || tone == Tone.MintSoft;
        if (isSurface && TryGetComponent(out Button button) && button.transition == Selectable.Transition.ColorTint)
            TintForPointer(button);
    }

    /// <summary>The tint can only darken, unless it is multiplied: dark buttons have to light up instead.</summary>
    private static void TintForPointer(Button button)
    {
        var colors = button.colors;
        colors.colorMultiplier = Theme.IsDark ? 1.5f : 1;
        colors.normalColor = colors.selectedColor = colors.disabledColor = Theme.IsDark ? Grey(1 / 1.5f) : Color.white;
        colors.highlightedColor = Theme.IsDark ? Color.white : new Color(0.93f, 0.96f, 0.94f);
        colors.pressedColor = Theme.IsDark ? Grey(0.85f) : new Color(0.85f, 0.9f, 0.87f);
        button.colors = colors;
    }

    private static Color Grey(float value) => new Color(value, value, value);
}
