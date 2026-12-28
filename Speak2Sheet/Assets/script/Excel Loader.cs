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



public class ExcelLoader : MonoBehaviour
{

    [Header("Auto-Save")]
    [SerializeField] private AutoSaveController autoSaveController;

    [Header("Lookup Settings")]
    [Tooltip("Column index used when finding rows by Name")]
    [SerializeField] private int nameColumnIndex = 1;

    [SerializeField] private GameObject editableCellPrefab;
    [SerializeField] private GameObject columnHeaderCellPrefab;
    [SerializeField] private GameObject rowHeaderCellPrefab;
    [SerializeField] private GameObject placeholderCellPrefab;


    public int NameColumnIndex => nameColumnIndex;


    [Header("UI References")]
    [SerializeField] private Button openExcelButton;
    [SerializeField] private RectTransform gridContent;
    [SerializeField] private GameObject cellPrefab; // Prefab with a TextMeshProUGUI component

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

    // Expose for other scripts or UI
    public List<int> DesiredColumns => desiredColumns;
    public int StartRowIndex => startRowIndex;
    public int IdColumnIndex => idColumnIndex;
    public int GradeColumnIndex => gradeColumnIndex;
    public void SetIdColumnIndex(int idx)    { idColumnIndex    = idx; RememberColumns(); }
    public void SetNameColumnIndex(int idx)  { nameColumnIndex  = idx; RememberColumns(); }
    public void SetGradeColumnIndex(int idx) { gradeColumnIndex = idx; RememberColumns(); }

    private void RememberColumns()
    {
        if (gradebook != null) SavedSettings.SetColumnsFor(gradebook.FilePath, idColumnIndex, nameColumnIndex, gradeColumnIndex);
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
        FileBrowser.SetFilters(true, new FileBrowser.Filter("Excel Files", ".xls", ".xlsx"));
        FileBrowser.SetDefaultFilter(".xlsx");
        openExcelButton.onClick.AddListener(ShowFileDialog);
        saveButton.onClick.AddListener(OnSaveButtonClicked);
        // Existing code…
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
{
    // ensure only Excel files are shown
    FileBrowser.SetFilters(true, new FileBrowser.Filter("Excel Files", ".xls", ".xlsx"));
    FileBrowser.SetDefaultFilter(".xlsx");
    
    FileBrowser.ShowLoadDialog(
        paths => LoadAndDisplayExcel(paths[0]),
        () => Debug.Log("Excel load canceled"),
        FileBrowser.PickMode.Files,
        false,
        null,
        null,
        "Select Excel File",
        "Open"
    );
}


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
            Loaded?.Invoke();
            Noticed?.Invoke(recognised ? "columns_found" : "columns_check", new object[]
            {
                ColumnIndexToLetter(idColumnIndex), ColumnIndexToLetter(nameColumnIndex), ColumnIndexToLetter(gradeColumnIndex)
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

    /// <summary>
    /// Re-applies the current DesiredColumns & startRowIndex settings to the grid.
    /// </summary>
    public void RefreshDisplay()
    {
         Debug.Log($"[ExcelLoader] RefreshDisplay() called; DesiredColumns now = [{string.Join(",", desiredColumns)}]");
        if (gradebook != null)
            PopulateGrid();
    }

    private void PopulateGrid()
{
    // 1) clear out old
    foreach (Transform child in gridContent) Destroy(child.gameObject);

    // 2) tell GridLayoutGroup we want (N+1) columns
    var grid = gridContent.GetComponent<GridLayoutGroup>();
    grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
    grid.constraintCount = desiredColumns.Count + 1;

    int dataRowStart = startRowIndex;

    // --- HEADER ROW (y = –1) ---

    // 3a) corner cell placeholder
    var corner = Instantiate(placeholderCellPrefab, gridContent);
    
    corner.GetComponentInChildren<TextMeshProUGUI>()?.SetText("");

    // 3b) column letters (or placeholders)
    foreach (int c in desiredColumns)
    {
        if (c >= 0 && c < gradebook.ColumnCount)
        {
            // real header
            string letter = ColumnIndexToLetter(c);
            var hdr = Instantiate(columnHeaderCellPrefab, gridContent);
            hdr.GetComponent<CellController>().Initialize(-1, c, letter);
        }
        else
        {
            // empty placeholder
            var ph = Instantiate(placeholderCellPrefab, gridContent);
            
            ph.GetComponentInChildren<TextMeshProUGUI>()?.SetText("");
        }
    }

    // --- DATA ROWS ---
    for (int r = dataRowStart; r < gradebook.RowCount; r++)
    {
        // 4a) row‐header (always exists)
        int displayNumber = (r - dataRowStart) + 1;
        var rowHdr = Instantiate(rowHeaderCellPrefab, gridContent);
        rowHdr.GetComponent<CellController>().Initialize(r, -1, displayNumber.ToString());

        // 4b) data columns or placeholders
        foreach (int c in desiredColumns)
        {
            if (c >= 0 && c < gradebook.ColumnCount)
            {
                var cellGO = Instantiate(editableCellPrefab, gridContent);
                var ctrl   = cellGO.GetComponent<CellController>();
                ctrl.Initialize(r, c, gradebook.GetText(r, c));
            }
            else
            {
                // maintain alignment with a blank slot
                var ph = Instantiate(placeholderCellPrefab, gridContent);
                
                ph.GetComponentInChildren<TextMeshProUGUI>()?.SetText("");
            }
        }
    }
}

private string ColumnIndexToLetter(int columnIndex)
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
    }

    /// <summary>
    /// Helper to read any cell's current string.
    /// </summary>
    public string GetCellValue(int rowIndex, int colIndex)
        => gradebook?.GetText(rowIndex, colIndex) ?? "";


}
