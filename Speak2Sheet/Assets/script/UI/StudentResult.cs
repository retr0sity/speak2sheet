using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One student in the list to pick from.</summary>
public class StudentResult : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private TMP_Text placeText; // the number to say
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text idText;
    [SerializeField] private TMP_Text gradeText;

    public void Show(int place, int student, string studentName, string id, string grade, Action<int> chosen)
    {
        placeText.text = place.ToString();
        nameText.text = studentName;
        idText.text = id;
        gradeText.text = grade;
        button.onClick.AddListener(() => chosen(student));
    }
}
