// ExcelLoader.cs
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using System.IO;
using System.Data;
using SimpleFileBrowser;
using ExcelDataReader;
using NPOI.SS.UserModel;
using NPOI.HSSF.UserModel;
using NPOI.XSSF.UserModel;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;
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


    // A single cell change
    private struct Change
    {
        public int RowIndex;
        public int ColIndex;
        public string OldValue;
    }

    // Stack to hold your history
    private Stack<Change> undoStack = new Stack<Change>();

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


    private string currentFilePath;
    private IWorkbook workbook;
    private ISheet sheet;
    private DataTable currentTable;

    public bool IsLoaded => sheet != null && currentTable != null;

    // Expose for other scripts or UI
    public List<int> DesiredColumns => desiredColumns;
    public int StartRowIndex => startRowIndex;
    public int IdColumnIndex => idColumnIndex;
    public int GradeColumnIndex => gradeColumnIndex;
    public void SetIdColumnIndex(int idx)    => idColumnIndex    = idx;
    public void SetNameColumnIndex(int idx)  => nameColumnIndex  = idx;
    public void SetGradeColumnIndex(int idx) => gradeColumnIndex = idx;

    private void Awake()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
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
        if (undoStack.Count == 0)
        {
            Debug.Log("Nothing to undo.");
            return;
        }

        var change = undoStack.Pop();
        // revert the sheet
        var row = sheet.GetRow(change.RowIndex) ?? sheet.CreateRow(change.RowIndex);
        var cell = row.GetCell(change.ColIndex) ?? row.CreateCell(change.ColIndex);
        cell.SetCellValue(change.OldValue);

        // revert the DataTable
        if (currentTable != null
            && change.RowIndex < currentTable.Rows.Count
            && change.ColIndex < currentTable.Columns.Count)
        {
            currentTable.Rows[change.RowIndex][change.ColIndex] = change.OldValue;
        }

        PopulateGrid(currentTable);
        Debug.Log($"Undid change at row {change.RowIndex + 1}, col {change.ColIndex + 1}: restored '{change.OldValue}'");

        // disable if we're out of history
        undoButton.interactable = (undoStack.Count > 0);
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
        if (string.IsNullOrEmpty(currentFilePath) || workbook == null)
        {
            Debug.LogError("No file loaded to save!");
            return;
        }

        try
        {
            using (var fs = new FileStream(currentFilePath, FileMode.Create, FileAccess.Write))
            {
                workbook.Write(fs);
            }
            Debug.Log("Excel file saved to disk.");
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to save Excel file: {ex.Message}");
        }
    }

    public void SaveFile()
    {
        OnSaveButtonClicked();
    }



    public void LoadAndDisplayExcel(string filePath)
    {
        try
        {
            currentFilePath = filePath;
            using (var stream = File.Open(filePath, FileMode.Open, FileAccess.Read))
            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                var config = new ExcelDataSetConfiguration
                {
                    UseColumnDataType = false,
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false }
                };
                var dataSet = reader.AsDataSet(config);
                if (dataSet.Tables.Count > 0)
                    currentTable = dataSet.Tables[0];
                else
                {
                    Debug.LogWarning("No worksheets found in Excel file.");
                    return;
                }
            }

            using (var fs = File.Open(filePath, FileMode.Open, FileAccess.Read))
                workbook = WorkbookFactory.Create(fs);
            sheet = workbook.GetSheetAt(0);

            PopulateGrid(currentTable);
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to load Excel file: {ex.Message}");
        }
    }

    /// <summary>
    /// Re-applies the current DesiredColumns & startRowIndex settings to the grid.
    /// </summary>
    public void RefreshDisplay()
    {
         Debug.Log($"[ExcelLoader] RefreshDisplay() called; DesiredColumns now = [{string.Join(",", desiredColumns)}]");
        if (currentTable != null)
            PopulateGrid(currentTable);
    }

    private void PopulateGrid(DataTable table)
{
    // 1) clear out old
    foreach (Transform child in gridContent) Destroy(child.gameObject);

    // 2) tell GridLayoutGroup we want (N+1) columns
    var grid = gridContent.GetComponent<GridLayoutGroup>();
    grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
    grid.constraintCount = desiredColumns.Count + 1;

    int dataRowStart = startRowIndex;
    int dataRowCount = table.Rows.Count - dataRowStart;

    // --- HEADER ROW (y = –1) ---

    // 3a) corner cell placeholder
    var corner = Instantiate(placeholderCellPrefab, gridContent);
    
    corner.GetComponentInChildren<TextMeshProUGUI>()?.SetText("");

    // 3b) column letters (or placeholders)
    foreach (int c in desiredColumns)
    {
        if (c >= 0 && c < table.Columns.Count)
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
    for (int r = dataRowStart; r < table.Rows.Count; r++)
    {
        // 4a) row‐header (always exists)
        int displayNumber = (r - dataRowStart) + 1;
        var rowHdr = Instantiate(rowHeaderCellPrefab, gridContent);
        rowHdr.GetComponent<CellController>().Initialize(r, -1, displayNumber.ToString());

        // 4b) data columns or placeholders
        foreach (int c in desiredColumns)
        {
            if (c >= 0 && c < table.Columns.Count)
            {
                var cellGO = Instantiate(editableCellPrefab, gridContent);
                var ctrl   = cellGO.GetComponent<CellController>();
                ctrl.Initialize(r, c, table.Rows[r][c]?.ToString());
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
    {
        var values = new List<string>();
        for (int r = startRowIndex; currentTable != null && r < currentTable.Rows.Count; r++)
            values.Add(GetCellValue(r, columnIndex));
        return values;
    }

    /// <summary>
    /// Retrieves the grade value for a given table row, using the configured grade column.
    /// </summary>
    public string GetGradeForRow(int rowIndex)
    {
        if (currentTable == null || rowIndex < startRowIndex || rowIndex >= currentTable.Rows.Count)
            return string.Empty;
        return currentTable.Rows[rowIndex][gradeColumnIndex]?.ToString() ?? string.Empty;
    }

    public void UpdateCell(int rowIndex, int colIndex, string newValue)
    {
        if (sheet == null || workbook == null || string.IsNullOrEmpty(currentFilePath))
        {
            Debug.LogError("No workbook loaded. Cannot update cell.");
            return;
        }

        // --- capture old value ---
        var row = sheet.GetRow(rowIndex) ?? sheet.CreateRow(rowIndex);
        var cell = row.GetCell(colIndex) ?? row.CreateCell(colIndex);
        string oldValue = cell.ToString();
        undoStack.Push(new Change
        {
            RowIndex = rowIndex,
            ColIndex = colIndex,
            OldValue = oldValue
        });

        // --- now apply the new one ---
        if (double.TryParse(newValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
        {
            cell.SetCellValue(d);      // writes as a numeric cell
            

        }
        else
        {
            cell.SetCellValue(newValue); // fallback to text
        }


        // also update your in-memory DataTable
        if (currentTable != null
            && rowIndex < currentTable.Rows.Count
            && colIndex < currentTable.Columns.Count)
        {
            currentTable.Rows[rowIndex][colIndex] = newValue;
        }

        PopulateGrid(currentTable);
        Debug.Log($"Cell updated in-memory at row {rowIndex + 1}, col {colIndex + 1} => {newValue}");
        autoSaveController.TriggerAutoSave(); // call your auto-save logic
                                              // enable Undo button now that we have history
        if (undoButton != null)
            undoButton.interactable = true;
    }


    private void OnDestroy()
    {
        openExcelButton.onClick.RemoveListener(ShowFileDialog);
    }

    /// <summary>
    /// Helper to read any cell's current string.
    /// </summary>
    public string GetCellValue(int rowIndex, int colIndex)
    {
        if (currentTable == null
         || rowIndex < 1
         || rowIndex >= currentTable.Rows.Count
         || colIndex < 0
         || colIndex >= currentTable.Columns.Count)
            return "";
        return currentTable.Rows[rowIndex][colIndex]?.ToString() ?? "";
    }


}
