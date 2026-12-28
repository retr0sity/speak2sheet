using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Asks what to do with unsaved changes before they would be lost.</summary>
public class UnsavedDialog : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button discardButton;
    [SerializeField] private Button cancelButton;

    private Action save, discard;

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        saveButton.onClick.AddListener(() => Close(save));
        discardButton.onClick.AddListener(() => Close(discard));
        cancelButton.onClick.AddListener(() => Close(null));
        window.SetActive(false);
    }

    public void Ask(Action onSave, Action onDiscard)
    {
        save = onSave;
        discard = onDiscard;
        window.SetActive(true);
    }

    private void Close(Action next)
    {
        window.SetActive(false);
        next?.Invoke();
    }
}
