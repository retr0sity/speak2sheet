using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens and closes the settings window.</summary>
public class SettingsPanel : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private Button openButton;
    [SerializeField] private Button[] closeButtons;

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
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private void Close() => window.SetActive(false);
}
