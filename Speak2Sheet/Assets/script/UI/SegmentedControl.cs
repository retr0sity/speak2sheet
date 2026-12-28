using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A row of buttons of which exactly one is chosen.</summary>
public class SegmentedControl : MonoBehaviour
{
    [SerializeField] private Button[] segments;

    private int chosen = -1;

    public event Action<int> Changed;

    private void Awake()
    {
        for (int i = 0; i < segments.Length; i++)
        {
            int index = i;
            segments[i].onClick.AddListener(() =>
            {
                Show(index);
                Changed?.Invoke(index);
            });
        }
    }

    // The look may have changed while the window was closed
    private void OnEnable()
    {
        Theme.Changed += Draw;
        Draw();
    }

    private void OnDisable() => Theme.Changed -= Draw;

    /// <summary>Marks a segment as chosen without raising <see cref="Changed"/>.</summary>
    public void Show(int index)
    {
        chosen = index;
        Draw();
    }

    private void Draw()
    {
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i].image.color = i == chosen ? Theme.Get(Tone.Raised) : Color.clear;
            segments[i].GetComponentInChildren<TMP_Text>().color = i == chosen ? Theme.Get(Tone.Ink) : Theme.Get(Tone.InkSoft);
        }
    }
}
