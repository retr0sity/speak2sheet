using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens and closes the settings window.</summary>
public class SettingsPanel : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private Button openButton;
    [SerializeField] private Button[] closeButtons;
    [SerializeField] private EmailWindow emailWindow; // these open on top of this one
    [SerializeField] private WhatsNew whatsNew;
    [SerializeField] private SegmentedControl tabs;
    [SerializeField] private GameObject[] pages; // in the order of the tabs

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        openButton.onClick.AddListener(Open);
        tabs.Changed += ShowPage;
        foreach (var button in closeButtons)
            button.onClick.AddListener(Close);
        Close();
    }

    private void Update()
    {
        if (!IsOpen || !Input.GetKeyDown(KeyCode.Escape)) return;
        if (emailWindow.IsOpen) emailWindow.Close();
        else if (whatsNew.IsOpen) whatsNew.Close();
        else Close();
    }

    private void Open()
    {
        window.SetActive(true);
        tabs.Show(0);
        ShowPage(0);
    }

    private void ShowPage(int index)
    {
        for (int i = 0; i < pages.Length; i++) pages[i].SetActive(i == index);
    }

    private void Close() => window.SetActive(false);
}
