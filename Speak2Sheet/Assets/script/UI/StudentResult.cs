using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One student in the list of search results.</summary>
public class StudentResult : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text idText;
    [SerializeField] private TMP_Text gradeText;

    public int Row { get; private set; }

    public void Show(int row, string studentName, string id, string grade, Action<int> chosen)
    {
        Row = row;
        nameText.text = studentName;
        idText.text = id;
        gradeText.text = grade;
        button.onClick.AddListener(() => chosen(row));
        SetChosen(false);
    }

    public void SetChosen(bool isChosen)
    {
        button.image.color = isChosen ? Theme.Mint : Theme.ForestLight;
        nameText.color = isChosen ? Theme.Forest : Theme.Cream;
        idText.color = isChosen ? Theme.Forest : Theme.CreamSoft;
        gradeText.color = isChosen ? Theme.Forest : Theme.Mint;
    }
}
