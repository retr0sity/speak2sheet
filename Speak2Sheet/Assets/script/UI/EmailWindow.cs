using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Asks how to email a problem report. Without a mail program Windows may only open an empty browser tab, which
/// the app cannot notice, so the window offers other ways and stays open until it is closed.
/// </summary>
public class EmailWindow : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text message;
    [SerializeField] private TMP_Text address;
    [SerializeField] private Button gmailButton;
    [SerializeField] private Button programButton;
    [SerializeField] private TMP_Text programText;
    [SerializeField] private Button copyButton;
    [SerializeField] private TMP_Text copyText;
    [SerializeField] private Button closeButton;
    [SerializeField] private TMP_Text closeText;

    private string subject, body;

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        gmailButton.onClick.AddListener(() => Application.OpenURL(ProblemReport.ByGmail(subject, body)));
        programButton.onClick.AddListener(() => Application.OpenURL(ProblemReport.ByEmail(subject, body)));
        copyButton.onClick.AddListener(() =>
        {
            GUIUtility.systemCopyBuffer = ProblemReport.AsText(subject, body);
            message.text = Texts.Get("email_copied");
        });
        closeButton.onClick.AddListener(Close);
        Close();
    }

    public void Open(string reportSubject, string reportBody)
    {
        subject = reportSubject;
        body = reportBody;
        title.text = Texts.Get("email_title");
        message.text = Texts.Get("email_text");
        address.text = ProblemReport.Address;
        programText.text = Texts.Get("email_program");
        copyText.text = Texts.Get("email_copy");
        closeText.text = Texts.Get("update_close");
        window.SetActive(true);
    }

    public void Close() => window.SetActive(false);
}
