using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Speak2Sheet
{
    /// <summary>One cell that was written on this computer.</summary>
    internal readonly struct CellChange
    {
        public readonly int Row, Column;
        public readonly object Value; // a double or a string, "" for an emptied cell

        public CellChange(int row, int column, object value)
        {
            Row = row;
            Column = column;
            Value = value;
        }
    }

    /// <summary>The contents of a table, for comparing two versions of it.</summary>
    internal sealed class Cells
    {
        private readonly List<object[]> rows; // null for what cannot be compared: results of formulas, dates and the like

        private Cells(IEnumerable<object[]> rows) => this.rows = rows.ToList();

        public int RowCount => rows.Count;
        public int ColumnCount => rows.Select(r => r.Length).DefaultIfEmpty(0).Max();

        public static Cells Of(Spreadsheet file)
        {
            var formulas = file.FormulaCells();
            return new Cells(file.Table.Rows.Cast<DataRow>().Select((row, r) => row.ItemArray
                .Select((value, c) => formulas.Contains((r, c)) ? null : value == DBNull.Value ? "" : value is double || value is string ? value : null).ToArray()));
        }

        /// <param name="answer">Of Google Sheets, with "values" as a list of rows.</param>
        public static Cells Of(XElement answer)
            => new Cells((answer.Element("values")?.Elements() ?? Enumerable.Empty<XElement>()).Select(row => row.Elements().Select(cell =>
                (string)cell.Attribute("type") == "number" ? double.Parse(cell.Value, CultureInfo.InvariantCulture)
                : (string)cell.Attribute("type") == "string" ? cell.Value : (object)null).ToArray()));

        public object Value(int row, int column)
            => row < rows.Count && column < rows[row].Length ? rows[row][column] : "";

        /// <summary>Equal for equal contents; the number 7 and the text "7" are the same here.</summary>
        public string Text(int row, int column)
        {
            object value = Value(row, column);
            return value is double number ? number.ToString("G12", CultureInfo.InvariantCulture) : (value as string)?.Replace("\r", "").Trim();
        }
    }

    /// <summary>Brings changes made on this computer into a file that others may have changed as well.</summary>
    internal static class Merge
    {
        public static List<CellChange> Changes(Cells before, Cells now)
        {
            var changes = new List<CellChange>();
            for (int row = 0; row < now.RowCount; row++)
                for (int column = 0; column < now.ColumnCount; column++)
                {
                    string text = now.Text(row, column);
                    if (text != null && text != before.Text(row, column)) changes.Add(new CellChange(row, column, now.Value(row, column)));
                }
            return changes;
        }

        /// <summary>
        /// Finds the place of every change in the other version. A student is recognised by everything else in the row,
        /// so rows may have moved, but a grade never ends up in the row of somebody else.
        /// </summary>
        /// <param name="replace">Whether to replace what others wrote in the same cells.</param>
        /// <returns>What still has to be written there, and whether the other version differs in more than these changes.</returns>
        public static (List<CellChange> write, bool othersChanged) Place(Cells before, List<CellChange> changes, Cells other, bool replace)
        {
            var write = new List<CellChange>();
            bool sameCells = false, moved = false;
            int columns = Math.Max(before.ColumnCount, other.ColumnCount);

            foreach (var inRow in changes.GroupBy(c => c.Row))
            {
                var changed = new HashSet<int>(inRow.Select(c => c.Column));
                int row = FindRow(before, inRow.Key, changed, other, columns);
                moved |= row != inRow.Key;
                foreach (var change in inRow)
                {
                    if (Title(before, change.Column, inRow.Key) != Title(other, change.Column, row)) throw new DriveException(DriveProblem.OtherLayout, "columns");
                    string old = before.Text(change.Row, change.Column), current = other.Text(row, change.Column);
                    if (current == Text(change)) continue;
                    if (old != null && current != null && old != current) sameCells = true;
                    write.Add(new CellChange(row, change.Column, change.Value));
                }
            }
            if (sameCells && !replace) throw new DriveException(DriveProblem.SameCells);

            var mine = new HashSet<(int, int)>(changes.Select(c => (c.Row, c.Column)));
            bool others = moved || sameCells || Enumerable.Range(0, Math.Max(before.RowCount, other.RowCount)).Any(row =>
                Enumerable.Range(0, columns).Any(column => !mine.Contains((row, column)) && !Same(before.Text(row, column), other.Text(row, column))));
            return (write, others);
        }

        private static string Text(CellChange change)
            => change.Value is double number ? number.ToString("G12", CultureInfo.InvariantCulture) : ((string)change.Value).Replace("\r", "").Trim();

        private static bool Same(string a, string b) => a == null || b == null || a == b;

        private static int FindRow(Cells before, int row, HashSet<int> changed, Cells other, int columns)
        {
            var fixedColumns = Enumerable.Range(0, columns).Where(c => !changed.Contains(c)).ToList();
            bool Matches(int candidate) => fixedColumns.All(c => Same(before.Text(row, c), other.Text(candidate, c)));
            if (Matches(row)) return row;

            // Somebody sorted the list, or added or removed a student
            bool hasContent = fixedColumns.Any(c => !string.IsNullOrEmpty(before.Text(row, c)));
            var found = hasContent ? Enumerable.Range(0, other.RowCount).Where(Matches).Take(2).ToList() : new List<int>();
            return found.Count == 1 ? found[0] : throw new DriveException(DriveProblem.OtherLayout, "rows");
        }

        /// <summary>The first text above a cell, which tells what the column is for.</summary>
        private static string Title(Cells cells, int column, int row)
            => Enumerable.Range(0, row).Select(r => cells.Value(r, column) as string).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text))?.Trim() ?? "";
    }
}
