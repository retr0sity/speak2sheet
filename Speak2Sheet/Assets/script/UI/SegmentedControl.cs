using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A row of buttons of which exactly one is chosen.</summary>
public class SegmentedControl : MonoBehaviour
{
    [SerializeField] private Button[] segments;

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

    /// <summary>Marks a segment as chosen without raising <see cref="Changed"/>.</summary>
    public void Show(int chosen)
    {
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i].image.color = i == chosen ? Theme.Card : Color.clear;
            segments[i].GetComponentInChildren<TMP_Text>().color = i == chosen ? Theme.Ink : Theme.InkSoft;
        }
    }
}
