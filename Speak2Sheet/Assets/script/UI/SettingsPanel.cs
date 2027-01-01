using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens and closes the settings window.</summary>
public class SettingsPanel : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private Button openButton;
    [SerializeField] private Button[] closeButtons;
    [SerializeField] private EmailWindow emailWindow; // opens on top of this one

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        openButton.onClick.AddListener(() => window.SetActive(true));
        foreach (var button in closeButtons)
            button.onClick.AddListener(Close);
        Close();
    }

    private void Update()
    {
        if (!IsOpen || !Input.GetKeyDown(KeyCode.Escape)) return;
        if (emailWindow.IsOpen) emailWindow.Close();
        else Close();
    }

    private void Close() => window.SetActive(false);
}
