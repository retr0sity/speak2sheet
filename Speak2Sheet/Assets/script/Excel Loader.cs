// ExcelLoader.cs
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using System.IO;
using SimpleFileBrowser;
using System.Collections.Generic;
using System.Linq;
using Speak2Sheet;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class ExcelLoader : MonoBehaviour
{
    [Header("Auto-Save")]
    [SerializeField] private AutoSaveController autoSaveController;

    [Header("Lookup Settings")]
    [Tooltip("Column index used when finding rows by Name")]
    [SerializeField] private int nameColumnIndex = 1;

    public int NameColumnIndex => nameColumnIndex;

    [Header("UI References")]
    [SerializeField] private Button openExcelButton;
    [SerializeField] private Button openFirstButton; // in the empty table
    [SerializeField] private GradeTable table;
    [SerializeField] private GameObject emptyState;
    [SerializeField] private TMP_Text fileNameText;
    [SerializeField] private TMP_Text summaryText;
    [SerializeField] private UISkin fileBrowserSkin;

    [Header("Display Settings")]
    [Tooltip("Which column indices to show in the grid")]  
    [SerializeField] private List<int> desiredColumns = new List<int> { 1, 3, 6, 7 };
    [Tooltip("Start displaying from this row index (0-based, include header if needed)")]
    [SerializeField] private int startRowIndex = 1;

    [Header("Lookup Settings")]
    [Tooltip("Column index used when finding rows by ID")]  
    [SerializeField] private int idColumnIndex = 3;
    [Tooltip("Column index used for grades lookup")]  
    [SerializeField] private int gradeColumnIndex = 7;

    [Header("Save Controls")]
    [SerializeField] private Button saveButton;   // assign in the Inspector
    [SerializeField] private Button undoButton;   // assign in the Inspector

    private Gradebook gradebook;

    /// <summary>Raised with a SpeechToTextUI key and its argument when something must be shown to the user.</summary>
    public event Action<string, string> Failed;

    /// <summary>Raised with a SpeechToTextUI key and its arguments for messages that are not errors.</summary>
    public event Action<string, object[]> Noticed;

    /// <summary>Raised after another file was opened; row numbers from the previous one are void.</summary>
    public event Action Loaded;

    public bool IsLoaded => gradebook != null;
    public int ColumnCount => gradebook?.ColumnCount ?? 0;

    // Expose for other scripts or UI
    public List<int> DesiredColumns => desiredColumns;
    public int StartRowIndex => startRowIndex;
    public int IdColumnIndex => idColumnIndex;
    public int GradeColumnIndex => gradeColumnIndex;
    public void SetIdColumnIndex(int idx)    { idColumnIndex    = idx; ColumnsChanged(); }
    public void SetNameColumnIndex(int idx)  { nameColumnIndex  = idx; ColumnsChanged(); }
    public void SetGradeColumnIndex(int idx) { gradeColumnIndex = idx; ColumnsChanged(); }

    private void ColumnsChanged()
    {
        if (gradebook == null) return;
        SavedSettings.SetColumnsFor(gradebook.FilePath, idColumnIndex, nameColumnIndex, gradeColumnIndex);
        RefreshDisplay();
    }

    public void SetColumnDisplayed(int column, bool displayed)
    {
        desiredColumns.Remove(column);
        if (displayed) desiredColumns.Add(column);
        desiredColumns.Sort();
        SavedSettings.SetDisplayedColumns(desiredColumns);
        RefreshDisplay();
    }

    private void Awake()
    {
        desiredColumns = SavedSettings.DisplayedColumns(desiredColumns);
        openExcelButton.onClick.AddListener(ShowFileDialog);
        openFirstButton.onClick.AddListener(ShowFileDialog);
        table.Edited += UpdateCell;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        FileBrowser.Skin = fileBrowserSkin;
        saveButton.interactable = false;
        fileNameText.text = summaryText.text = "";
        saveButton.onClick.AddListener(OnSaveButtonClicked);
        if (undoButton != null)
        {
            undoButton.onClick.AddListener(UndoLastChange);
            undoButton.interactable = false;  // disabled until you have something to undo
        }
    }

    private void UndoLastChange()
    {
        if (gradebook == null || !gradebook.Undo()) return;

        RefreshDisplay();
        UpdateUndoButton();
        autoSaveController.TriggerAutoSave();
    }

    private void UpdateUndoButton()
    {
        if (undoButton != null)
            undoButton.interactable = gradebook != null && gradebook.CanUndo;
    }

    private void ShowFileDialog()
        => FilePicker.Open("pick_gradebook", Texts.Get("pick_excel"), new[] { ".xls", ".xlsx" }, LoadAndDisplayExcel);

    private void OnSaveButtonClicked()
    {
        if (TrySave()) Noticed?.Invoke("saved", new object[0]);
    }

    private bool TrySave()
    {
        if (gradebook == null)
        {
            Failed?.Invoke("no_file", null);
            return false;
        }

        try
        {
            gradebook.Save();
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to save Excel file: {ex.Message}");
            Failed?.Invoke("save_failed", null);
            return false;
        }
    }

    /// <summary>Saves without reporting success, for auto-save.</summary>
    public void SaveFile() => TrySave();

    public void LoadAndDisplayExcel(string filePath)
    {
        try
        {
            gradebook = Gradebook.Load(filePath);
            bool recognised = ApplyDetectedLayout();
            PopulateGrid();
            UpdateUndoButton();
            saveButton.interactable = true;
            fileNameText.text = Path.GetFileName(filePath);
            Loaded?.Invoke();
            Noticed?.Invoke(recognised ? "columns_found" : "columns_check", new object[]
            {
                ColumnLetter(idColumnIndex), ColumnLetter(nameColumnIndex), ColumnLetter(gradeColumnIndex)
            });
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to load Excel file: {ex.Message}");
            Failed?.Invoke(ex is IOException ? "load_failed" : "load_invalid", null);
        }
    }

    /// <summary>Uses the columns chosen earlier for this file, or else the ones it names itself. What is not recognised keeps its current setting.</summary>
    /// <returns>Whether all three columns are known.</returns>
    private bool ApplyDetectedLayout()
    {
        var layout = HeaderDetector.Detect(gradebook);
        startRowIndex = layout.HeaderRow + 1 ?? 0; // without headers show every row, so nobody is left out
        var chosen = SavedSettings.ColumnsFor(gradebook.FilePath);
        idColumnIndex = chosen?[0] ?? layout.IdColumn ?? idColumnIndex;
        nameColumnIndex = chosen?[1] ?? layout.NameColumn ?? nameColumnIndex;
        gradeColumnIndex = chosen?[2] ?? layout.GradeColumn ?? gradeColumnIndex;

        foreach (int column in new[] { idColumnIndex, nameColumnIndex, gradeColumnIndex })
            if (!desiredColumns.Contains(column))
                desiredColumns.Add(column);
        desiredColumns.Sort();
        return chosen != null || layout.IsComplete;
    }

    /// <summary>Shows the gradebook again after its contents or the settings changed.</summary>
    public void RefreshDisplay()
    {
        if (gradebook != null) PopulateGrid();
    }

    private void PopulateGrid()
    {
        emptyState.SetActive(false);
        table.Show(gradebook, desiredColumns, startRowIndex, gradeColumnIndex);

        var names = GetColumn(nameColumnIndex);
        var grades = GetColumn(gradeColumnIndex);
        int students = names.Count(name => name.Trim().Length > 0);
        int graded = names.Zip(grades, (name, grade) => name.Trim().Length > 0 && grade.Trim().Length > 0).Count(done => done);
        summaryText.text = Texts.Get("summary", graded, students);
    }

    private void OnLocaleChanged(Locale locale) => RefreshDisplay();

    /// <summary>"D · ΑΓΜ", or only the letter when the column has no title.</summary>
    public string ColumnName(int column)
    {
        string title = gradebook != null && startRowIndex > 0 ? gradebook.GetText(startRowIndex - 1, column).Trim() : "";
        return title.Length > 0 ? $"{ColumnLetter(column)} · {title}" : ColumnLetter(column);
    }

    public void SelectRow(int row) => table.Select(row);

    public void FlashGrade(int row) => table.Flash(row);

    /// <summary>0 => A, 26 => AA</summary>
    public static string ColumnLetter(int columnIndex)
    {
        var s = "";
        while (columnIndex >= 0)
        {
            int rem = columnIndex % 26;
            s = (char)('A' + rem) + s;
            columnIndex = (columnIndex / 26) - 1;
        }
        return s;
    }

    public List<int> FindRowsByName(string query)
        => StudentMatcher.FindByName(GetColumn(nameColumnIndex), query).Select(i => i + startRowIndex).ToList();

    public List<int> FindRowsById(string query)
        => StudentMatcher.FindById(GetColumn(idColumnIndex), query).Select(i => i + startRowIndex).ToList();

    private List<string> GetColumn(int columnIndex)
        => gradebook?.GetColumn(columnIndex, startRowIndex) ?? new List<string>();

    public void UpdateCell(int rowIndex, int colIndex, string newValue)
    {
        if (gradebook == null)
        {
            Debug.LogError("No workbook loaded. Cannot update cell.");
            return;
        }

        var outcome = gradebook.Edit(rowIndex, colIndex, newValue, colIndex == gradeColumnIndex);
        if (outcome == EditOutcome.Unchanged) return;

        RefreshDisplay(); // also puts the old value back after a rejected edit
        if (outcome == EditOutcome.Rejected)
        {
            Failed?.Invoke("invalid_grade", newValue);
            return;
        }

        UpdateUndoButton();
        autoSaveController.TriggerAutoSave();
    }

    private void OnDestroy()
    {
        openExcelButton.onClick.RemoveListener(ShowFileDialog);
        table.Edited -= UpdateCell;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    /// <summary>
    /// Helper to read any cell's current string.
    /// </summary>
    public string GetCellValue(int rowIndex, int colIndex)
        => gradebook?.GetText(rowIndex, colIndex) ?? "";

}
