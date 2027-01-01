using UnityEngine;
using UnityEngine.UI;

/// <summary>Makes everything in the window larger, and makes room for that where it gets narrow.</summary>
[DefaultExecutionOrder(-90)]
[RequireComponent(typeof(CanvasScaler))]
public class TextSize : MonoBehaviour
{
    private static readonly float[] Scales = { 1, 1.2f, 1.4f };
    private static readonly Vector2 Reference = new Vector2(1920, 1080);
    private const float Narrow = 1560, Margin = 32, Logo = 68;

    [SerializeField] private SegmentedControl sizes; // in the order of Scales
    [SerializeField] private GameObject[] wideOnly;
    [SerializeField] private RectTransform[] besideLogo; // move next to the logo when those are hidden
    [SerializeField] private RectTransform[] windows;

    private RectTransform canvas;
    private float usualLeft;

    private void Awake()
    {
        canvas = (RectTransform)transform;
        usualLeft = besideLogo[0].offsetMin.x;
        sizes.Changed += Choose;
        sizes.Show(SavedSettings.TextSize);
        Apply();
    }

    private void OnDestroy()
    {
        if (sizes != null) sizes.Changed -= Choose;
    }

    private void Choose(int index)
    {
        SavedSettings.TextSize = index;
        Apply();
    }

    private void Apply() => GetComponent<CanvasScaler>().referenceResolution = Reference / Scales[SavedSettings.TextSize];

    private void LateUpdate()
    {
        bool isNarrow = canvas.rect.width < Narrow;
        if (wideOnly[0].activeSelf == isNarrow)
        {
            foreach (var part in wideOnly) part.SetActive(!isNarrow);
            foreach (var text in besideLogo) text.offsetMin = new Vector2(isNarrow ? Logo : usualLeft, text.offsetMin.y);
        }

        // The settings are nearly as high as the screen already, so they cannot grow as much
        foreach (var window in windows)
        {
            if (!window.gameObject.activeInHierarchy) continue;
            float fit = Mathf.Min(1, (canvas.rect.width - Margin) / window.rect.width, (canvas.rect.height - Margin) / window.rect.height);
            if (!Mathf.Approximately(window.localScale.x, fit)) window.localScale = new Vector3(fit, fit, 1);
        }
    }
}
