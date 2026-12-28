using UnityEngine;
using UnityEngine.UI;

/// <summary>Fades a whole button, label and icon included, while it cannot be used.</summary>
[RequireComponent(typeof(Selectable), typeof(CanvasGroup))]
public class FadeWhenDisabled : MonoBehaviour
{
    private Selectable button;
    private CanvasGroup group;

    private void Awake()
    {
        button = GetComponent<Selectable>();
        group = GetComponent<CanvasGroup>();
    }

    private void Update() => group.alpha = button.interactable ? 1 : 0.45f;
}
