using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    /// <summary>Where a gradebook keeps its headers and columns. Null means "not recognised".</summary>
    public sealed class GradebookLayout
    {
        public int? HeaderRow, IdColumn, NameColumn, GradeColumn;

        public bool IsComplete => IdColumn.HasValue && NameColumn.HasValue && GradeColumn.HasValue;
    }

    /// <summary>Finds the header row and the ID, name and grade columns from Greek or English titles.</summary>
    public static class HeaderDetector
    {
        private const int RowsToSearch = 20;
        private const int ColumnsToSearch = 26; // the settings offer A-Z
        private const int LongestTitle = 40;    // longer cells are document titles, not column titles

        // Best match first. "ΑΜ" is listed in Greek and Latin letters, which look the same.
        private static readonly string[] IdTitles =
        {
            "ΑΓΜ", "ΑΡΙΘΜΟΣ ΜΗΤΡΩΟΥ", "ΑΜ", "ΑΕΜ", "ΜΗΤΡΩΟ", "STUDENT ID", "STUDENT NUMBER", "REGISTRATION NUMBER", "ID", "AM", "AEM"
        };
        private static readonly string[] NameTitles =
        {
            "ΟΝΟΜΑΤΕΠΩΝΥΜΟ", "ΕΠΩΝΥΜΟ", "ΕΠΙΘΕΤΟ", "FULL NAME", "STUDENT NAME", "LAST NAME", "SURNAME", "FAMILY NAME", "NAME", "STUDENT", "ΦΟΙΤΗΤΗΣ", "ΟΝΟΜΑ"
        };
        private static readonly string[] SurnameTitles = { "ΕΠΩΝΥΜΟ", "ΕΠΙΘΕΤΟ", "LAST NAME", "SURNAME", "FAMILY NAME" };
        private static readonly string[] FirstNameTitles = { "ΟΝΟΜΑ", "FIRST NAME", "GIVEN NAME", "NAME" };
        private static readonly string[] GradeTitles =
        {
            "ΤΕΛΙΚΟΣ ΒΑΘΜΟΣ", "ΤΕΛΙΚΗ ΒΑΘΜΟΛΟΓΙΑ", "FINAL GRADE", "ΒΑΘΜΟΛΟΓΙΑ", "ΒΑΘΜΟΣ", "GRADE", "MARK", "SCORE"
        };

        public static GradebookLayout Detect(Gradebook book)
        {
            var best = new GradebookLayout();
            int bestCount = 1; // a single matching title could be anything

            for (int row = 0; row < Math.Min(RowsToSearch, book.RowCount); row++)
            {
                var titles = Enumerable.Range(0, Math.Min(ColumnsToSearch, book.ColumnCount))
                    .Select(column => Clean(book.GetText(row, column))).ToList();

                int? id = Find(titles, IdTitles, column => HasData(book, row, column));
                int? name = Find(titles, NameTitles, column => HasData(book, row, column));
                // Guessing between "Βαθμός Α" and "Βαθμός Β" could put grades in the wrong column.
                int? grade = Find(titles, GradeTitles, _ => true, allowTies: false);

                int count = (id.HasValue ? 1 : 0) + (name.HasValue ? 1 : 0) + (grade.HasValue ? 1 : 0);
                if (count <= bestCount) continue;
                bestCount = count;
                best = new GradebookLayout { HeaderRow = row, IdColumn = id, NameColumn = name, GradeColumn = grade };
            }
            return best;
        }

        /// <summary>The column with the first names, if the name column holds only surnames.</summary>
        public static int? FirstNameColumn(Gradebook book, int headerRow, int nameColumn)
        {
            string TitleOf(int column) => Clean(book.GetText(headerRow, column));
            if (!SurnameTitles.Contains(TitleOf(nameColumn))) return null;

            var columns = Enumerable.Range(0, Math.Min(ColumnsToSearch, book.ColumnCount))
                .Where(column => FirstNameTitles.Contains(TitleOf(column))).ToList();
            return columns.Count == 1 ? columns[0] : (int?)null;
        }

        private static int? Find(List<string> titles, string[] wanted, Func<int, bool> isUsable, bool allowTies = true)
        {
            var matches = titles
                .Select((title, column) => (rank: Rank(title, wanted), column))
                .Where(m => m.rank.HasValue && isUsable(m.column))
                .OrderBy(m => m.rank.Value).ToList();

            if (matches.Count == 0) return null;
            if (!allowTies && matches.Count > 1 && matches[0].rank == matches[1].rank) return null;
            return matches[0].column;
        }

        private static int? Rank(string title, string[] wanted)
        {
            if (title.Length == 0 || title.Length > LongestTitle) return null;
            int exact = Array.IndexOf(wanted, title);
            if (exact >= 0) return exact;
            int partial = Array.FindIndex(wanted, w => (" " + title + " ").Contains(" " + w + " "));
            return partial >= 0 ? wanted.Length + partial : (int?)null;
        }

        private static bool HasData(Gradebook book, int headerRow, int column)
            => book.GetColumn(column, headerRow + 1).Any(text => text.Trim().Length > 0);

        /// <summary>"Α.Μ." => "ΑΜ", "Student_ID:" => "STUDENT ID"</summary>
        private static string Clean(string title)
            => Regex.Replace(TextNormalizer.Normalize(title).Replace(".", ""), @"[^\p{L}\p{N}]+", " ").Trim();
    }
}
