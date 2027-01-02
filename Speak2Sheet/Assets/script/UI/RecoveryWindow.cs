using System;
using System.IO;
using System.Linq;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Offers the gradebook that was open when the app or the computer was turned off without warning.</summary>
public class RecoveryWindow : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private TMP_Text fileText;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private TMP_Text lastText;
    [SerializeField] private TMP_Text unsavedText;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button otherButton;

    private Action accepted, declined;

    public bool IsOpen => window.activeSelf;

    private void Awake()
    {
        continueButton.onClick.AddListener(() => Close(accepted));
        otherButton.onClick.AddListener(() => Close(declined));
        window.SetActive(false);
    }

    public void Ask(RecoveryRecord record, Action onContinue, Action onOther)
    {
        accepted = onContinue;
        declined = onOther;
        fileText.text = Path.GetFileName(record.FilePath);
        countText.text = Texts.Get("summary", record.Graded, record.Students);
        lastText.text = record.LastGrade == "" ? "" : Texts.Get("resume_last", record.LastStudent, record.LastGrade);
        unsavedText.text = record.Unsaved.Count == 0 ? "" : Describe(record.Unsaved.Count, record.Unsaved.All(cell => cell.IsGrade));
        window.SetActive(true);
    }

    /// <summary>"2 grades that had not been saved were recovered."</summary>
    public static string Describe(int count, bool onlyGrades)
        => !onlyGrades ? Texts.Get("recovered_changes", count)
            : count == 1 ? Texts.Get("recovered_one")
            : Texts.Get("recovered_grades", count);

    private void Close(Action next)
    {
        window.SetActive(false);
        next?.Invoke();
    }
}
