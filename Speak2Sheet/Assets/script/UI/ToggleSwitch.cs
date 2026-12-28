using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws a Toggle as a sliding switch.</summary>
[RequireComponent(typeof(Toggle))]
public class ToggleSwitch : MonoBehaviour
{
    [SerializeField] private Image track;
    [SerializeField] private RectTransform knob;
    [SerializeField] private float travel = 28;

    private Toggle toggle;
    private float position;

    private void Awake() => toggle = GetComponent<Toggle>();

    private void OnEnable()
    {
        Theme.Changed += Redraw;
        Draw(toggle.isOn ? 1 : 0);
    }

    private void OnDisable() => Theme.Changed -= Redraw;

    private void Update()
    {
        float target = toggle.isOn ? 1 : 0;
        if (position != target) Draw(Mathf.MoveTowards(position, target, Time.unscaledDeltaTime * 8));
    }

    private void Redraw() => Draw(position);

    private void Draw(float at)
    {
        position = at;
        track.color = Color.Lerp(Theme.Get(Tone.Line), Theme.Get(Tone.Green), at);
        knob.anchoredPosition = new Vector2((at - 0.5f) * travel, 0);
    }
}
