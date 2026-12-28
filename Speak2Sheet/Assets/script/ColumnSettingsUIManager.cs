using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Settings for which columns hold the IDs, names and grades, and which ones are shown.</summary>
public class ColumnSettingsUIManager : MonoBehaviour
{
    private const int ColumnsOffered = 26; // A-Z

    public TMP_Dropdown idColumnDropdown;
    public TMP_Dropdown nameColumnDropdown;
    public TMP_Dropdown gradeColumnDropdown;

    [Tooltip("Copied once for every column of the open file")]
    [SerializeField] private Toggle columnToggleTemplate;
    [SerializeField] private GameObject columnSection; // hidden while no file is open

    public ExcelLoader excelLoader;

    private readonly List<Toggle> columnToggles = new List<Toggle>();

    private void Start()
    {
        columnToggleTemplate.gameObject.SetActive(false);
        ShowCurrentColumns();
        excelLoader.Loaded += ShowCurrentColumns; // opening a file can change them

        idColumnDropdown.onValueChanged.AddListener(excelLoader.SetIdColumnIndex);
        nameColumnDropdown.onValueChanged.AddListener(excelLoader.SetNameColumnIndex);
        gradeColumnDropdown.onValueChanged.AddListener(excelLoader.SetGradeColumnIndex);
    }

    private void OnDestroy()
    {
        if (excelLoader != null) excelLoader.Loaded -= ShowCurrentColumns;
    }

    private void ShowCurrentColumns()
    {
        var names = Enumerable.Range(0, ColumnsOffered).Select(excelLoader.ColumnName).ToList();
        Fill(idColumnDropdown, names, excelLoader.IdColumnIndex);
        Fill(nameColumnDropdown, names, excelLoader.NameColumnIndex);
        Fill(gradeColumnDropdown, names, excelLoader.GradeColumnIndex);

        foreach (var toggle in columnToggles) Destroy(toggle.gameObject);
        columnToggles.Clear();
        columnSection.SetActive(excelLoader.IsLoaded);
        for (int i = 0; i < Mathf.Min(ColumnsOffered, excelLoader.ColumnCount); i++)
        {
            int column = i;
            var toggle = Instantiate(columnToggleTemplate, columnToggleTemplate.transform.parent);
            toggle.gameObject.SetActive(true);
            toggle.GetComponentInChildren<TMP_Text>().text = ExcelLoader.ColumnLetter(column);
            toggle.SetIsOnWithoutNotify(excelLoader.DesiredColumns.Contains(column));
            toggle.onValueChanged.AddListener(isOn => excelLoader.SetColumnDisplayed(column, isOn));
            columnToggles.Add(toggle);
        }
    }

    private static void Fill(TMP_Dropdown dropdown, List<string> names, int chosen)
    {
        dropdown.ClearOptions();
        dropdown.AddOptions(names);
        dropdown.SetValueWithoutNotify(chosen);
    }
}
