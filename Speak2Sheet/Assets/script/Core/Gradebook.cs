using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using NPOI.SS.UserModel;

namespace Speak2Sheet
{
    public enum EditOutcome { Rejected, Unchanged, Applied }

    /// <summary>The file on disk is no longer the one that was opened or last saved.</summary>
    public sealed class ChangedElsewhereException : IOException
    {
        public ChangedElsewhereException() : base("Another program changed the file.") { }
    }

    /// <summary>
    /// One open Excel file: its first worksheet, the edits made to it, and how it is saved.
    /// Undo history belongs to the file, so it can never leak into another one.
    /// </summary>
    public sealed class Gradebook
    {
        private readonly struct Change
        {
            public readonly int Row, Column;
            public readonly Action RestoreCell;
            public readonly object OldValue;

            public Change(int row, int column, Action restoreCell, object oldValue)
            {
                Row = row;
                Column = column;
                RestoreCell = restoreCell;
                OldValue = oldValue;
            }
        }

        private readonly string path;
        private readonly IWorkbook workbook;
        private readonly ISheet sheet;
        private readonly DataTable table;
        private readonly Stack<Change> undoStack = new Stack<Change>();
        private byte[] onDisk; // as opened or last saved here
        private bool backedUp;

        // ExcelDataReader needs the legacy code pages, which are not registered by default.
        static Gradebook() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        private Gradebook(string path, byte[] content, IWorkbook workbook, DataTable table)
        {
            this.path = path;
            onDisk = content;
            this.workbook = workbook;
            this.table = table;
            sheet = workbook.GetSheetAt(0);
        }

        public string FilePath => path;
        public int RowCount => table.Rows.Count;
        public int ColumnCount => table.Columns.Count;
        public bool CanUndo => undoStack.Count > 0;
        public bool HasUnsavedChanges { get; private set; }

        /// <summary>Copy of the file as it was when opened, made the first time it is saved.</summary>
        public string BackupPath => Path.Combine(
            Path.GetDirectoryName(path) ?? "",
            Path.GetFileNameWithoutExtension(path) + ".backup" + Path.GetExtension(path));

        public static Gradebook Load(string path)
        {
            path = Path.GetFullPath(path);
            byte[] bytes = File.ReadAllBytes(path);

            DataTable table;
            using (var reader = ExcelReaderFactory.CreateReader(new MemoryStream(bytes)))
            {
                var tables = reader.AsDataSet(new ExcelDataSetConfiguration
                {
                    UseColumnDataType = false,
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false }
                }).Tables;
                if (tables.Count == 0) throw new InvalidDataException("The file has no worksheets.");
                table = tables[0];
            }
            return new Gradebook(path, bytes, WorkbookFactory.Create(new MemoryStream(bytes)), table);
        }

        /// <summary>The text shown for a cell, or "" when it is outside the sheet.</summary>
        public string GetText(int row, int column)
            => Contains(row, column) ? table.Rows[row][column]?.ToString() ?? "" : "";

        public List<string> GetColumn(int column, int startRow)
            => Enumerable.Range(startRow, Math.Max(0, RowCount - startRow)).Select(r => GetText(r, column)).ToList();

        /// <summary>
        /// Writes user input to a cell. In the grade column, anything containing digits must be a
        /// valid grade. Elsewhere, input only becomes a number if that cannot change what was typed.
        /// </summary>
        public EditOutcome Edit(int row, int column, string text, bool isGrade)
        {
            if (row < 0 || row >= RowCount || column < 0) return EditOutcome.Rejected;
            text = (text ?? "").Trim();
            if (text == GetText(row, column)) return EditOutcome.Unchanged;

            var sheetRow = sheet.GetRow(row) ?? sheet.CreateRow(row);
            var cell = sheetRow.GetCell(column);

            object value;
            if (text.Length == 0) value = DBNull.Value;
            else if (isGrade)
            {
                if (Grade.TryParse(text, out decimal grade)) value = (double)grade;
                else if (text.Any(char.IsDigit)) return EditOutcome.Rejected;
                else value = text;
            }
            else if (cell?.CellType != CellType.String && TryParsePlainNumber(text, out double number)) value = number;
            else value = text;

            while (table.Columns.Count <= column) table.Columns.Add(null, typeof(object));

            undoStack.Push(new Change(row, column, CaptureCell(sheetRow, column), table.Rows[row][column]));
            WriteCell(sheetRow, column, value);
            table.Rows[row][column] = value;
            sheet.ForceFormulaRecalculation = true; // averages etc. must not keep their old results
            HasUnsavedChanges = true;
            return EditOutcome.Applied;
        }

        /// <summary>Reverts the latest edit, including the cell's original type.</summary>
        public bool Undo()
        {
            if (undoStack.Count == 0) return false;
            var change = undoStack.Pop();
            change.RestoreCell();
            table.Rows[change.Row][change.Column] = change.OldValue;
            HasUnsavedChanges = true;
            return true;
        }

        /// <summary>
        /// Writes to a temporary file and then swaps it in, so a failed save leaves the original intact.
        /// Grades that another program saved meanwhile are never lost: unless told to replace that version,
        /// this throws <see cref="ChangedElsewhereException"/>, and otherwise it keeps a copy of it.
        /// </summary>
        public void Save(bool replaceOtherVersion = false)
        {
            byte[] current = File.Exists(path) ? File.ReadAllBytes(path) : null; // null when it was moved or deleted
            bool changed = current != null && !current.SequenceEqual(onDisk);
            if (changed && !replaceOtherVersion) throw new ChangedElsewhereException();

            byte[] content;
            using (var stream = new MemoryStream())
            {
                workbook.Write(stream, true);
                content = stream.ToArray();
            }

            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, content);

                if (!backedUp)
                {
                    File.WriteAllBytes(BackupPath, onDisk);
                    backedUp = true;
                }
                if (changed) File.WriteAllBytes(OtherVersionPath(), current);
                if (current == null) File.Move(temp, path);
                else File.Replace(temp, path, null);
                onDisk = content;
                HasUnsavedChanges = false;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        /// <summary>A free name such as "grades.other.xlsx" or "grades.other 2.xlsx".</summary>
        private string OtherVersionPath()
        {
            for (int i = 1; ; i++)
            {
                string other = Path.Combine(Path.GetDirectoryName(path) ?? "",
                    Path.GetFileNameWithoutExtension(path) + ".other" + (i > 1 ? " " + i : "") + Path.GetExtension(path));
                if (!File.Exists(other)) return other;
            }
        }

        private bool Contains(int row, int column)
            => row >= 0 && row < RowCount && column >= 0 && column < ColumnCount;

        private static bool TryParsePlainNumber(string text, out double number)
        {
            number = 0;
            // No leading zeros (IDs), no thousands separators, nothing beyond double precision.
            return Regex.IsMatch(text, @"^-?(0|[1-9][0-9]{0,11})([.,][0-9]{1,2})?$")
                && double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }

        private static void WriteCell(IRow row, int column, object value)
        {
            var cell = row.GetCell(column);
            if (cell != null && cell.CellType == CellType.Formula)
            {
                // Setting a value on a formula cell would keep the formula, so start from a fresh cell.
                var style = cell.CellStyle;
                row.RemoveCell(cell);
                cell = row.CreateCell(column);
                cell.CellStyle = style;
            }
            cell = cell ?? row.CreateCell(column);

            if (value is double number) cell.SetCellValue(number);
            else if (value is string text) cell.SetCellValue(text);
            else cell.SetCellType(CellType.Blank);
        }

        /// <summary>Remembers a cell's exact content and returns the action that puts it back.</summary>
        private static Action CaptureCell(IRow row, int column)
        {
            var cell = row.GetCell(column);
            if (cell == null)
                return () =>
                {
                    var added = row.GetCell(column);
                    if (added != null) row.RemoveCell(added);
                };

            switch (cell.CellType)
            {
                case CellType.Numeric:
                    double number = cell.NumericCellValue;
                    return () => row.GetCell(column).SetCellValue(number);
                case CellType.String:
                    var text = cell.RichStringCellValue;
                    return () => row.GetCell(column).SetCellValue(text);
                case CellType.Boolean:
                    bool flag = cell.BooleanCellValue;
                    return () => row.GetCell(column).SetCellValue(flag);
                case CellType.Formula:
                    string formula = cell.CellFormula;
                    return () => row.GetCell(column).SetCellFormula(formula);
                case CellType.Error:
                    byte error = cell.ErrorCellValue;
                    return () => row.GetCell(column).SetCellErrorValue(error);
                default:
                    return () => row.GetCell(column).SetCellType(CellType.Blank);
            }
        }
    }
}
