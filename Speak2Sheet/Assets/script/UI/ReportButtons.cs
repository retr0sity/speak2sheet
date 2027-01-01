using UnityEngine;
using UnityEngine.UI;
using Speak2Sheet;

/// <summary>Opens a prepared problem report. It never mentions the gradebook or anything in it.</summary>
public class ReportButtons : MonoBehaviour
{
    [SerializeField] private SpeechToTextManager speech;
    [SerializeField] private EmailWindow emailWindow;
    [SerializeField] private Button emailButton;
    [SerializeField] private Button gitHubButton;

    private void Awake()
    {
        emailButton.onClick.AddListener(() =>
            emailWindow.Open(Texts.Get("report_subject", Application.version), Body()));
        gitHubButton.onClick.AddListener(() => Application.OpenURL(ProblemReport.OnGitHub(Body())));
    }

    private string Body()
        => Texts.Get("report_body", Application.version, SystemInfo.operatingSystem,
            speech.IncludedModel ?? Texts.Get("report_other_model"));
}
