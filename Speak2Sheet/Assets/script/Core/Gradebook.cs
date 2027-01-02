using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    public enum EditOutcome { Rejected, Unchanged, Applied }

    /// <summary>The file on disk is no longer the one that was opened or last saved.</summary>
    public sealed class ChangedElsewhereException : IOException
    {
        public ChangedElsewhereException() : base("Another program changed the file.") { }
    }

    /// <summary>
    /// One open spreadsheet: its first worksheet, the edits made to it, and how it is saved.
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
        private readonly Spreadsheet file;
        private readonly DataTable table;
        private readonly Stack<Change> undoStack = new Stack<Change>();
        private byte[] onDisk; // as opened or last saved here
        private bool backedUp;
        private readonly Dictionary<(int row, int column), string> textInFile = new Dictionary<(int row, int column), string>(); // of changed cells

        // Old Excel and CSV files need the legacy code pages, which are not registered by default.
        static Gradebook() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        private Gradebook(string path, byte[] content, Spreadsheet file)
        {
            this.path = path;
            onDisk = content;
            this.file = file;
            table = file.Table;
        }

        public string FilePath => path;
        public int RowCount => table.Rows.Count;
        public int ColumnCount => table.Columns.Count;
        public bool CanUndo => undoStack.Count > 0;
        public bool HasUnsavedChanges { get; private set; }

        /// <summary>The cells whose text differs from the one in the file.</summary>
        public IReadOnlyCollection<(int row, int column)> UnsavedCells => textInFile.Keys;

        /// <summary>What the file holds for a cell, which may have been changed since.</summary>
        public string TextInFile(int row, int column)
            => textInFile.TryGetValue((row, column), out string text) ? text : GetText(row, column);

        /// <summary>Copy of the file as it was when opened, made the first time it is saved.</summary>
        public string BackupPath => Path.Combine(
            Path.GetDirectoryName(path) ?? "",
            Path.GetFileNameWithoutExtension(path) + ".backup" + Path.GetExtension(path));

        public static Gradebook Load(string path)
        {
            path = Path.GetFullPath(path);
            byte[] bytes = File.ReadAllBytes(path);
            return new Gradebook(path, bytes, Spreadsheet.Open(bytes));
        }

        /// <summary>A gradebook without a file, which cannot be saved.</summary>
        internal static Gradebook InMemory(byte[] content) => new Gradebook("", content, Spreadsheet.Open(content));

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

            object value;
            if (text.Length == 0) value = DBNull.Value;
            else if (isGrade)
            {
                if (Grade.TryParse(text, out decimal grade)) value = (double)grade;
                else if (text.Any(char.IsDigit)) return EditOutcome.Rejected;
                else value = text;
            }
            else if (!file.IsText(row, column) && TryParsePlainNumber(text, out double number)) value = number;
            else value = text;

            while (table.Columns.Count <= column) table.Columns.Add(null, typeof(object));

            undoStack.Push(new Change(row, column, file.Write(row, column, value), table.Rows[row][column]));
            SetValue(row, column, value);
            file.Recalculate();
            HasUnsavedChanges = true;
            return EditOutcome.Applied;
        }

        /// <summary>Reverts the latest edit, including the cell's original type.</summary>
        public bool Undo()
        {
            if (undoStack.Count == 0) return false;
            var change = undoStack.Pop();
            change.RestoreCell();
            SetValue(change.Row, change.Column, change.OldValue);
            file.Recalculate();
            HasUnsavedChanges = true;
            return true;
        }

        private void SetValue(int row, int column, object value)
        {
            string inFile = TextInFile(row, column);
            table.Rows[row][column] = value;
            if (GetText(row, column) == inFile) textInFile.Remove((row, column));
            else textInFile[(row, column)] = inFile;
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

            byte[] content = file.ToBytes();

            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Durable.Write(temp, content); // otherwise a power cut right after the swap could leave an empty file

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
                textInFile.Clear();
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
    }
}
