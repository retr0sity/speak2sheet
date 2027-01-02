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
    [SerializeField] private Button continueButton;  // opens the last file again
    [SerializeField] private TMP_Text continueText;
    [SerializeField] private UnsavedDialog unsavedDialog;
    [SerializeField] private RecoveryWindow recoveryWindow;
    [SerializeField] private GradeTable table;
    [SerializeField] private GameObject emptyState;
    [SerializeField] private TMP_Text fileNameText;
    [SerializeField] private TMP_Text summaryText;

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
    private Recovery recovery; // null while another window of the app uses it
    private string lastStudent = "", lastGrade = "";

    // While the tour shows invented students
    private bool isPractice;
    private Gradebook beforePractice;
    private List<int> columnsBeforePractice;

    /// <summary>Raised with a SpeechToTextUI key and its argument when something must be shown to the user.</summary>
    public event Action<string, string> Failed;

    /// <summary>Raised with a SpeechToTextUI key and its arguments for messages that are not errors.</summary>
    public event Action<string, object[]> Noticed;

    /// <summary>Raised after another file was opened; row numbers from the previous one are void.</summary>
    public event Action Loaded;

    /// <summary>Raised when a cell was typed or a change taken back with the mouse, not by voice.</summary>
    public event Action ChangedByHand;

    /// <summary>Whether the ID, name and grade columns were recognised or chosen for this file.</summary>
    public bool HasKnownColumns { get; private set; }

    public bool IsLoaded => gradebook != null;
    public int ColumnCount => gradebook?.ColumnCount ?? 0;

    // Expose for other scripts or UI
    public List<int> DesiredColumns => desiredColumns;
    public int StartRowIndex => startRowIndex;
    public int IdColumnIndex => idColumnIndex;
    public int GradeColumnIndex => gradeColumnIndex;
    public void SetIdColumnIndex(int idx)    { idColumnIndex    = idx; ColumnsChanged(); }
    public void SetNameColumnIndex(int idx)  { nameColumnIndex  = idx; FindFirstNames(); ColumnsChanged(); }
    public void SetGradeColumnIndex(int idx) { gradeColumnIndex = idx; ColumnsChanged(); }

    private int? firstNameColumn; // when the name column holds only surnames

    private void FindFirstNames()
        => firstNameColumn = gradebook != null && startRowIndex > 0
            ? HeaderDetector.FirstNameColumn(gradebook, startRowIndex - 1, nameColumnIndex)
            : null;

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
        continueButton.onClick.AddListener(Open);
        continueButton.gameObject.SetActive(File.Exists(SavedSettings.LastFile));
        continueText.text = Path.GetFileName(SavedSettings.LastFile);
        Application.wantsToQuit += OnWantsToQuit;
        table.Edited += OnEdited;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        saveButton.interactable = false;
        fileNameText.text = summaryText.text = "";
        saveButton.onClick.AddListener(OnSaveButtonClicked);
        if (undoButton != null)
        {
            undoButton.onClick.AddListener(UndoLastChange);
            undoButton.interactable = false;  // disabled until you have something to undo
        }
        recovery = Recovery.Open(Path.Combine(Application.persistentDataPath, "recovery"));
    }

    // --- In case the computer turns off ---

    private void Start()
    {
        var left = recovery?.Latest();
        if (left == null || !File.Exists(left.FilePath)) return;
        recoveryWindow.Ask(left, () => LoadAndDisplayExcel(left.FilePath), () =>
        {
            left.WasOffered = true;
            if (left.Unsaved.Count > 0) Protect(() => recovery.Write(left)); // comes back when that file is opened
            else Forget(left.FilePath);
            ShowFileDialog();
        });
    }

    /// <summary>Notes what is open and what is not in the file yet. Called after every change.</summary>
    private void Remember()
    {
        if (isPractice) return;
        var (graded, students) = CountGrades();
        Protect(() => recovery?.Write(new RecoveryRecord
        {
            FilePath = gradebook.FilePath,
            Graded = graded, Students = students,
            LastStudent = lastStudent, LastGrade = lastGrade,
            Unsaved = RecoveryRecord.UnsavedIn(gradebook, idColumnIndex, nameColumnIndex, gradeColumnIndex)
        }));
    }

    private void Forget(string filePath) => Protect(() => recovery?.Remove(filePath));

    /// <summary>Grading goes on even if nothing can be noted, for example because the disk is full.</summary>
    private static void Protect(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[Recovery] {e.Message}");
        }
    }

    /// <summary>Brings back what was not saved when this file was open last.</summary>
    /// <returns>Whether there was anything.</returns>
    private bool RestoreUnsaved(RecoveryRecord left)
    {
        if (left == null || left.Unsaved.Count == 0) return false;
        var lost = left.Restore(gradebook, idColumnIndex, nameColumnIndex);
        RefreshDisplay();
        UpdateUndoButton();
        autoSaveController.TriggerAutoSave();

        var restored = left.Unsaved.Except(lost).ToList();
        if (lost.Count > 0)
            Failed?.Invoke("recovery_conflict", string.Join(", ", lost.Select(cell => $"{cell.Student.Trim()}: {(cell.Text == "" ? "-" : cell.Text)}")));
        else
            Noticed?.Invoke(restored.Any(cell => !cell.IsGrade) ? "recovered_changes" : restored.Count == 1 ? "recovered_one" : "recovered_grades",
                new object[] { restored.Count });
        return true;
    }

    // Comes only after a proper end: then there is nothing to recover, and what was not saved was given up on purpose
    private void OnApplicationQuit()
    {
        var open = isPractice ? beforePractice : gradebook;
        if (open != null) Forget(open.FilePath);
        recovery?.Dispose();
        recovery = null;
    }

    private void UndoLastChange()
    {
        ChangedByHand?.Invoke();
        Undo();
    }

    /// <summary>Reverts the latest change, if there is one.</summary>
    public bool Undo()
    {
        if (gradebook == null || !gradebook.Undo()) return false;

        if (!isPractice) lastStudent = lastGrade = "";
        RefreshDisplay();
        UpdateUndoButton();
        autoSaveController.TriggerAutoSave();
        if (gradebook.HasUnsavedChanges) Remember(); // else saving has done that
        return true;
    }

    private void UpdateUndoButton()
    {
        if (undoButton != null)
            undoButton.interactable = gradebook != null && gradebook.CanUndo;
    }

    /// <summary>Opens the last gradebook, or asks for one if there is none.</summary>
    public void Open()
    {
        if (File.Exists(SavedSettings.LastFile)) LoadAndDisplayExcel(SavedSettings.LastFile);
        else ShowFileDialog();
    }

    public void ShowFileDialog() => AskAboutUnsaved(() =>
        FilePicker.Open("pick_gradebook", Texts.Get("pick_excel"), new[] { ".ods", ".fods", ".csv", ".tsv", ".xls", ".xlsm", ".xlsx" }, LoadAndDisplayExcel));

    /// <summary>Continues at once when nothing would be lost.</summary>
    public void AskAboutUnsaved(Action proceed)
    {
        if (!HasUnsavedChanges) proceed();
        else unsavedDialog.Ask(() => { if (TrySave()) proceed(); }, proceed);
    }

    private bool HasUnsavedChanges => gradebook != null && !isPractice && gradebook.HasUnsavedChanges;

    private bool quitting;

    private bool OnWantsToQuit()
    {
        if (quitting || !HasUnsavedChanges) return true;
        AskAboutUnsaved(() => { quitting = true; Application.Quit(); });
        return false;
    }

    /// <summary>Closes the app, unless there are unsaved changes and the user decides to stay.</summary>
    /// <param name="closing">Called when it is certain.</param>
    public void CloseApp(Action closing) => AskAboutUnsaved(() =>
    {
        quitting = true;
        closing();
        Application.Quit();
    });

    private void OnSaveButtonClicked() => SaveNow();

    /// <summary>Saves and says so.</summary>
    public void SaveNow()
    {
        if (TrySave()) Noticed?.Invoke(isPractice ? "practice" : "saved", new object[0]);
    }

    private bool toldAboutOtherVersion; // saving again on purpose then replaces it

    private bool TrySave(bool onPurpose = true)
    {
        if (gradebook == null)
        {
            Failed?.Invoke("no_file", null);
            return false;
        }
        if (isPractice) return true;

        try
        {
            gradebook.Save(onPurpose && toldAboutOtherVersion);
            toldAboutOtherVersion = false;
            Remember();
            return true;
        }
        catch (ChangedElsewhereException)
        {
            toldAboutOtherVersion = true;
            Failed?.Invoke("changed_elsewhere", null);
            return false;
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to save the file: {ex.Message}");
            Failed?.Invoke("save_failed", null);
            return false;
        }
    }

    /// <summary>Saves without reporting success, for auto-save.</summary>
    public void SaveFile() => TrySave(onPurpose: false);

    public void LoadAndDisplayExcel(string filePath)
    {
        try
        {
            var opened = Gradebook.Load(filePath);
            if (gradebook != null) Forget(gradebook.FilePath); // was saved, or given up on purpose
            gradebook = opened;
            toldAboutOtherVersion = false;
            bool recognised = ApplyDetectedLayout();
            PopulateGrid();
            UpdateUndoButton();
            saveButton.interactable = true;
            fileNameText.text = Path.GetFileName(filePath);
            SavedSettings.LastFile = gradebook.FilePath;
            HasKnownColumns = recognised;
            var left = recovery?.Find(gradebook.FilePath);
            lastStudent = left?.LastStudent ?? "";
            lastGrade = left?.LastGrade ?? "";
            Loaded?.Invoke();
            bool restored = RestoreUnsaved(left);
            Remember();
            if (!restored) Noticed?.Invoke(recognised ? "columns_found" : "columns_check", new object[]
            {
                ColumnLetter(idColumnIndex), ColumnLetter(nameColumnIndex), ColumnLetter(gradeColumnIndex)
            });
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to load the file: {ex.Message}");
            Failed?.Invoke(ex is IOException ? "load_failed" : "load_invalid", null);
        }
    }

    /// <summary>Whether a gradebook of the user comes back after the tour.</summary>
    public bool ReturnsFromPractice => beforePractice != null;

    /// <summary>Shows a gradebook that is never saved, until <see cref="ClosePractice"/>.</summary>
    public void OpenPractice(Gradebook book, string title)
    {
        if (!isPractice)
        {
            beforePractice = gradebook;
            columnsBeforePractice = desiredColumns;
        }
        isPractice = true;
        desiredColumns = new List<int>();
        Display(book, title);
        Noticed?.Invoke("idle", new object[0]);
    }

    /// <summary>Shows again what was open before.</summary>
    public void ClosePractice()
    {
        if (!isPractice) return;
        isPractice = false;
        desiredColumns = columnsBeforePractice;
        if (beforePractice != null) Display(beforePractice, Path.GetFileName(beforePractice.FilePath));
        else
        {
            gradebook = null;
            HasKnownColumns = false;
            emptyState.SetActive(true);
            saveButton.interactable = false;
            fileNameText.text = summaryText.text = "";
            UpdateUndoButton();
            Loaded?.Invoke();
        }
        beforePractice = null;
        Noticed?.Invoke("idle", new object[0]);
    }

    private void Display(Gradebook book, string title)
    {
        gradebook = book;
        HasKnownColumns = ApplyDetectedLayout();
        PopulateGrid();
        UpdateUndoButton();
        saveButton.interactable = true;
        fileNameText.text = title;
        Loaded?.Invoke();
    }

    /// <summary>Uses the columns chosen earlier for this file, or else the ones it names itself. What is not recognised keeps its current setting.</summary>
    /// <returns>Whether all three columns are known.</returns>
    private bool ApplyDetectedLayout()
    {
        var layout = HeaderDetector.Detect(gradebook);
        startRowIndex = layout.HeaderRow + 1 ?? 0; // without headers show every row, so nobody is left out
        var chosen = isPractice ? null : SavedSettings.ColumnsFor(gradebook.FilePath);
        idColumnIndex = chosen?[0] ?? layout.IdColumn ?? idColumnIndex;
        nameColumnIndex = chosen?[1] ?? layout.NameColumn ?? nameColumnIndex;
        gradeColumnIndex = chosen?[2] ?? layout.GradeColumn ?? gradeColumnIndex;

        FindFirstNames();

        foreach (int column in new[] { idColumnIndex, nameColumnIndex, firstNameColumn ?? nameColumnIndex, gradeColumnIndex })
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

        var (graded, students) = CountGrades();
        summaryText.text = isPractice ? Texts.Get("practice") : Texts.Get("summary", graded, students);
    }

    private (int graded, int students) CountGrades()
    {
        var names = GetColumn(nameColumnIndex);
        var grades = GetColumn(gradeColumnIndex);
        return (names.Zip(grades, (name, grade) => name.Trim().Length > 0 && grade.Trim().Length > 0).Count(done => done),
            names.Count(name => name.Trim().Length > 0));
    }

    private void OnLocaleChanged(Locale locale) => RefreshDisplay();

    /// <summary>"D · ΑΓΜ", or only the letter when the column has no title.</summary>
    public string ColumnName(int column)
    {
        string title = gradebook != null && startRowIndex > 0 ? gradebook.GetText(startRowIndex - 1, column).Trim() : "";
        return title.Length > 0 ? $"{ColumnLetter(column)} · {title}" : ColumnLetter(column);
    }

    public void SelectRow(int row) => table.Select(row);

    /// <summary>Scrolls to a grade that was just written and draws attention to it.</summary>
    public void ShowGrade(int row)
    {
        table.ScrollTo(row);
        table.Flash(row);
    }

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

    /// <summary>The names and IDs from the first student row on.</summary>
    public List<string> StudentNames => firstNameColumn.HasValue
        ? GetColumn(nameColumnIndex).Zip(GetColumn(firstNameColumn.Value), FullName).ToList()
        : GetColumn(nameColumnIndex);
    public List<string> StudentIds => GetColumn(idColumnIndex);

    public string StudentName(int row) => firstNameColumn.HasValue
        ? FullName(GetCellValue(row, nameColumnIndex), GetCellValue(row, firstNameColumn.Value))
        : GetCellValue(row, nameColumnIndex);

    private static string FullName(string surname, string firstName) => $"{surname.Trim()} {firstName.Trim()}".Trim();

    private List<string> GetColumn(int columnIndex)
        => gradebook?.GetColumn(columnIndex, startRowIndex) ?? new List<string>();

    private void OnEdited(int row, int column, string text)
    {
        ChangedByHand?.Invoke();
        UpdateCell(row, column, text);
    }

    /// <returns>Whether the cell now holds the value.</returns>
    public bool UpdateCell(int rowIndex, int colIndex, string newValue)
    {
        if (gradebook == null)
        {
            Debug.LogError("No workbook loaded. Cannot update cell.");
            return false;
        }

        var outcome = gradebook.Edit(rowIndex, colIndex, newValue, colIndex == gradeColumnIndex);
        if (outcome == EditOutcome.Unchanged) return true;

        RefreshDisplay(); // also puts the old value back after a rejected edit
        if (outcome == EditOutcome.Rejected)
        {
            Failed?.Invoke("invalid_grade", newValue);
            return false;
        }

        if (colIndex == gradeColumnIndex && !isPractice)
        {
            lastStudent = newValue == "" ? "" : StudentName(rowIndex);
            lastGrade = newValue;
        }
        UpdateUndoButton();
        autoSaveController.TriggerAutoSave();
        if (gradebook.HasUnsavedChanges) Remember(); // else saving has done that
        return true;
    }

    private void OnDestroy()
    {
        Application.wantsToQuit -= OnWantsToQuit;
        openExcelButton.onClick.RemoveListener(ShowFileDialog);
        table.Edited -= OnEdited;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    /// <summary>
    /// Helper to read any cell's current string.
    /// </summary>
    public string GetCellValue(int rowIndex, int colIndex)
        => gradebook?.GetText(rowIndex, colIndex) ?? "";

}
