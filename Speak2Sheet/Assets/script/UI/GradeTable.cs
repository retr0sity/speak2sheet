using System;
using System.Collections.Generic;
using System.Linq;
using Speak2Sheet;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shows a gradebook with a fixed header. Only the visible rows exist, and they are reused while
/// scrolling, so long lists stay fast. A double click edits a cell.
/// </summary>
public class GradeTable : MonoBehaviour, IPointerClickHandler
{
    private const float RowHeight = 54, NumberWidth = 76, Padding = 18;
    private const float NarrowestColumn = 110, WidestColumn = 380;
    private const int RowsToMeasure = 60;

    [SerializeField] private ScrollRect scroll;
    [SerializeField] private RectTransform header;       // moves sideways with the rows
    [SerializeField] private Image rowTemplate;
    [SerializeField] private RectTransform rowLine;      // in the row template
    [SerializeField] private TMP_Text cellTemplate;
    [SerializeField] private TMP_Text headerTemplate;
    [SerializeField] private Image gradeColumnTint;
    [SerializeField] private Image flash;                // fades out over a grade that was just written
    [SerializeField] private TMP_InputField editField;

    private sealed class Row
    {
        public Image Background;
        public TMP_Text Number;
        public TMP_Text[] Cells;
    }

    private readonly List<Row> rows = new List<Row>();
    private readonly List<GameObject> headers = new List<GameObject>();
    private Gradebook book;
    private List<int> columns = new List<int>();
    private float[] lefts = new float[0], widths = new float[0];
    private int firstRow, gradeColumn;
    private int selected = -1;
    private Vector2 builtFor;
    private (int row, int column) editing = (-1, -1);

    /// <summary>Raised with row, column and new text.</summary>
    public event Action<int, int, string> Edited;

    private void Awake()
    {
        rowTemplate.gameObject.SetActive(false);
        cellTemplate.gameObject.SetActive(false);
        headerTemplate.gameObject.SetActive(false);
        editField.gameObject.SetActive(false);
        gradeColumnTint.enabled = flash.enabled = false;
        scroll.onValueChanged.AddListener(_ => FillRows());
        editField.onEndEdit.AddListener(EndEdit);
        Theme.Changed += ApplyTheme;
        ApplyTheme();
    }

    private void OnDestroy() => Theme.Changed -= ApplyTheme;

    private void ApplyTheme()
    {
        editField.caretColor = Theme.Get(Tone.GreenInk);
        editField.selectionColor = Theme.Get(Tone.MintMedium);
        flash.enabled = false;
        if (book != null) Build();
    }

    private void LateUpdate()
    {
        if (book != null && scroll.viewport.rect.size != builtFor) Build();

        if (flash.enabled)
        {
            var color = flash.color;
            color.a = Mathf.MoveTowards(color.a, 0, Time.unscaledDeltaTime / 1.5f);
            flash.color = color;
            flash.enabled = color.a > 0;
        }
    }

    public void Show(Gradebook gradebook, IEnumerable<int> shownColumns, int firstDataRow, int gradeColumnIndex)
    {
        if (gradebook != book)
        {
            scroll.content.anchoredPosition = Vector2.zero;
            selected = -1;
            flash.enabled = false;
        }
        book = gradebook;
        columns = shownColumns.Where(c => c >= 0 && c < book.ColumnCount).ToList();
        firstRow = firstDataRow;
        gradeColumn = gradeColumnIndex;
        Build();
    }

    /// <summary>Highlights a student and scrolls to them; -1 for nobody.</summary>
    public void Select(int row)
    {
        selected = row;
        if (row >= 0) ScrollTo(row);
        FillRows();
    }

    public void ScrollTo(int row)
    {
        float height = scroll.viewport.rect.height;
        float bottom = Mathf.Max(0, scroll.content.rect.height - height);
        float y = Mathf.Clamp((row - firstRow + 0.5f) * RowHeight - height / 2, 0, bottom);
        scroll.velocity = Vector2.zero;
        scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, y);
        FillRows();
    }

    /// <summary>Draws attention to a grade that was just written.</summary>
    public void Flash(int row)
    {
        int column = columns.IndexOf(gradeColumn);
        if (column < 0) return;
        Place(flash.rectTransform, lefts[column], (row - firstRow) * RowHeight, widths[column], RowHeight);
        flash.color = Theme.Get(Tone.Flash);
        flash.enabled = true;
    }

    public void OnPointerClick(PointerEventData click)
    {
        if (book == null || click.clickCount != 2) return;
        if (!RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, click.position, click.pressEventCamera)) return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(scroll.content, click.position, click.pressEventCamera, out var at);
        int row = firstRow + Mathf.FloorToInt(-at.y / RowHeight);
        int column = Array.FindLastIndex(lefts, left => at.x >= left);
        if (column >= 0 && at.x < lefts[column] + widths[column] && row >= firstRow && row < book.RowCount) BeginEdit(row, column);
    }

    private void BeginEdit(int row, int column)
    {
        editing = (row, columns[column]);
        Place((RectTransform)editField.transform, lefts[column], (row - firstRow) * RowHeight, widths[column], RowHeight);
        editField.transform.SetAsLastSibling();
        editField.gameObject.SetActive(true);
        editField.text = book.GetText(row, columns[column]);
        editField.ActivateInputField();
    }

    private void EndEdit(string text)
    {
        if (editing.row < 0) return;
        var (row, column) = editing;
        editing = (-1, -1);
        editField.gameObject.SetActive(false);
        if (!editField.wasCanceled) Edited?.Invoke(row, column, text);
    }

    private void Build()
    {
        foreach (var row in rows) Destroy(row.Background.gameObject);
        foreach (var title in headers) Destroy(title);
        rows.Clear();
        headers.Clear();

        if (builtFor != scroll.viewport.rect.size) flash.enabled = false; // the columns move
        builtFor = scroll.viewport.rect.size;
        MeasureColumns(builtFor.x);
        rowLine.sizeDelta = new Vector2(0, 1 / rowTemplate.canvas.rootCanvas.scaleFactor); // one pixel
        int count = Mathf.Max(0, book.RowCount - firstRow);
        float width = NumberWidth + widths.Sum();
        scroll.content.sizeDelta = new Vector2(width, count * RowHeight);

        for (int i = 0; i < columns.Count; i++)
        {
            var title = Instantiate(headerTemplate, header);
            title.gameObject.SetActive(true);
            title.text = Title(columns[i]);
            title.color = columns[i] == gradeColumn ? Theme.Get(Tone.GreenInk) : Theme.Get(Tone.InkSoft);
            Place(title.rectTransform, lefts[i] + Padding, 0, widths[i] - Padding, header.rect.height);
            headers.Add(title.gameObject);
        }

        int grade = columns.IndexOf(gradeColumn);
        gradeColumnTint.enabled = grade >= 0;
        if (grade >= 0)
            Place(gradeColumnTint.rectTransform, lefts[grade], 0, widths[grade], count * RowHeight);

        int visible = Mathf.Min(count, Mathf.CeilToInt(builtFor.y / RowHeight) + 1);
        for (int i = 0; i < visible; i++) rows.Add(CreateRow(width));
        editField.transform.SetAsLastSibling();
        FillRows();
    }

    private Row CreateRow(float width)
    {
        var background = Instantiate(rowTemplate, scroll.content);
        background.gameObject.SetActive(true);
        background.rectTransform.sizeDelta = new Vector2(width, RowHeight);

        TMP_Text Cell(float left, float cellWidth)
        {
            var cell = Instantiate(cellTemplate, background.transform);
            cell.gameObject.SetActive(true);
            Place(cell.rectTransform, left + Padding, 0, cellWidth - Padding, RowHeight);
            return cell;
        }

        var row = new Row { Background = background, Number = Cell(0, NumberWidth) };
        row.Number.color = Theme.Get(Tone.InkSoft);
        row.Cells = columns.Select((column, i) => Cell(lefts[i], widths[i])).ToArray();
        for (int i = 0; i < columns.Count; i++)
            if (columns[i] == gradeColumn) row.Cells[i].fontStyle = FontStyles.Bold;
        return row;
    }

    private void FillRows()
    {
        if (book == null) return;
        header.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, header.anchoredPosition.y);

        int count = book.RowCount - firstRow;
        int top = Mathf.Clamp(Mathf.FloorToInt(scroll.content.anchoredPosition.y / RowHeight), 0, Mathf.Max(0, count - rows.Count));
        for (int i = 0; i < rows.Count; i++)
        {
            int index = firstRow + top + i;
            rows[i].Background.rectTransform.anchoredPosition = new Vector2(0, -(top + i) * RowHeight);
            rows[i].Background.color = index == selected ? Theme.Get(Tone.MintMedium) : Color.clear;
            rows[i].Number.text = (top + i + 1).ToString();
            for (int c = 0; c < columns.Count; c++)
                rows[i].Cells[c].text = book.GetText(index, columns[c]);
        }
    }

    /// <summary>The title from the file, or the column letter when the file has no header row.</summary>
    private string Title(int column)
    {
        string title = firstRow > 0 ? book.GetText(firstRow - 1, column).Trim() : "";
        return title.Length > 0 ? title : ExcelLoader.ColumnLetter(column);
    }

    private void MeasureColumns(float available)
    {
        float Measure(TMP_Text template, string text) => template.GetPreferredValues(text, 10000, RowHeight).x;

        widths = columns.Select(column =>
        {
            float widest = Measure(headerTemplate, Title(column));
            for (int row = firstRow; row < Mathf.Min(book.RowCount, firstRow + RowsToMeasure); row++)
                widest = Mathf.Max(widest, Measure(cellTemplate, book.GetText(row, column)));
            return Mathf.Clamp(widest + 2 * Padding, NarrowestColumn, WidestColumn);
        }).ToArray();

        float stretch = Mathf.Max(1, (available - NumberWidth) / Mathf.Max(1, widths.Sum()));
        lefts = new float[widths.Length];
        float left = NumberWidth;
        for (int i = 0; i < widths.Length; i++)
        {
            widths[i] *= stretch;
            lefts[i] = left;
            left += widths[i];
        }
    }

    private static void Place(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(left, -top);
        rect.sizeDelta = new Vector2(width, height);
    }
}
