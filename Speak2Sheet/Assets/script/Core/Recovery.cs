using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Speak2Sheet
{
    /// <summary>What is remembered about an open gradebook, in case the computer turns off before it is closed.</summary>
    public sealed class RecoveryRecord
    {
        /// <summary>A cell that is not in the file yet.</summary>
        public sealed class Cell
        {
            public int Row, Column;
            public bool IsGrade;
            public string Student = ""; // ID and name, because rows may be sorted in the meantime
            public string InFile = "";  // what the file holds there
            public string Text = "";
        }

        public string FilePath = "";
        public int Graded, Students;
        public string LastStudent = "", LastGrade = "";
        public bool WasOffered; // and declined, so that it is not offered at every start
        public List<Cell> Unsaved = new List<Cell>();

        private const string Format = "speak2sheet recovery 1";

        internal string Write()
        {
            var lines = new List<string[]>
            {
                new[] { Format }, new[] { FilePath },
                new[] { Number(Graded), Number(Students), LastStudent, LastGrade, WasOffered ? "1" : "0" }
            };
            lines.AddRange(Unsaved.Select(c => new[] { Number(c.Row), Number(c.Column), c.IsGrade ? "1" : "0", c.Student, c.InFile, c.Text }));
            lines.Add(new[] { "end" }); // tells a complete record from one that was cut off
            return string.Concat(lines.Select(line => string.Join("\t", line.Select(Escape)) + "\n"));
        }

        /// <returns>Null when the text is no complete record.</returns>
        internal static RecoveryRecord Read(string text)
        {
            var lines = text.Split('\n').Select(line => line.Split('\t').Select(Unescape).ToArray()).ToList();
            if (lines.Count < 5 || lines[0][0] != Format || lines[lines.Count - 2][0] != "end") return null;
            try
            {
                var summary = lines[2];
                return new RecoveryRecord
                {
                    FilePath = lines[1][0],
                    Graded = Number(summary[0]), Students = Number(summary[1]),
                    LastStudent = summary[2], LastGrade = summary[3], WasOffered = summary[4] == "1",
                    Unsaved = lines.Skip(3).Take(lines.Count - 5).Select(c => new Cell
                    {
                        Row = Number(c[0]), Column = Number(c[1]), IsGrade = c[2] == "1", Student = c[3], InFile = c[4], Text = c[5]
                    }).ToList()
                };
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException) { return null; }
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        private static string Escape(string text)
            => text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r");

        private static string Unescape(string text)
        {
            var result = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\' || i + 1 == text.Length) { result.Append(text[i]); continue; }
                char c = text[++i];
                result.Append(c == 't' ? '\t' : c == 'n' ? '\n' : c == 'r' ? '\r' : c);
            }
            return result.ToString();
        }

        // --- Gradebook ---

        /// <summary>Notes everything that is not in the file yet.</summary>
        public static List<Cell> UnsavedIn(Gradebook book, int idColumn, int nameColumn, int gradeColumn)
            => book.UnsavedCells.Select(cell => new Cell
            {
                Row = cell.row, Column = cell.column, IsGrade = cell.column == gradeColumn,
                Student = Student(book, cell.row, idColumn, nameColumn),
                InFile = book.TextInFile(cell.row, cell.column), Text = book.GetText(cell.row, cell.column)
            }).ToList();

        /// <summary>
        /// Writes the unsaved cells into the gradebook again. Leaves out those whose student is gone
        /// and those that somebody else has filled in since.
        /// </summary>
        /// <returns>The cells that were left out.</returns>
        public List<Cell> Restore(Gradebook book, int idColumn, int nameColumn)
        {
            var students = Enumerable.Range(0, book.RowCount).Select(row => Student(book, row, idColumn, nameColumn)).ToList();
            var left = new List<Cell>();
            foreach (var cell in Unsaved)
            {
                int row = RowOf(cell, students);
                string now = row < 0 ? null : book.GetText(row, cell.Column);
                if (now == cell.Text) continue; // was saved after all
                if (now != cell.InFile || !Write(book, row, cell)) left.Add(cell);
            }
            return left;
        }

        private static bool Write(Gradebook book, int row, Cell cell)
            => book.Edit(row, cell.Column, cell.Text, cell.IsGrade) != EditOutcome.Rejected
                || book.Edit(row, cell.Column, cell.Text, false) != EditOutcome.Rejected;

        private static int RowOf(Cell cell, List<string> students)
        {
            if (cell.Row >= 0 && cell.Row < students.Count && students[cell.Row] == cell.Student) return cell.Row;
            if (cell.Student.Trim().Length == 0) return -1;
            int found = students.IndexOf(cell.Student);
            return found == students.LastIndexOf(cell.Student) ? found : -1;
        }

        // As the file has them, even while one of them is being corrected
        private static string Student(Gradebook book, int row, int idColumn, int nameColumn)
            => $"{book.TextInFile(row, idColumn).Trim()} {book.TextInFile(row, nameColumn).Trim()}";
    }

    /// <summary>
    /// Keeps one record per open gradebook in a folder and removes it when the gradebook is closed properly.
    /// A record that is still there at the next start means that the app was interrupted.
    /// </summary>
    public sealed class Recovery : IDisposable
    {
        private const int KeepDays = 60;

        private readonly string folder;
        private readonly FileStream running; // held while the app runs, so that a second one does not take its records for leftovers

        private Recovery(string folder, FileStream running)
        {
            this.folder = folder;
            this.running = running;
        }

        /// <returns>Null when another running app uses the folder, or when it cannot be written.</returns>
        public static Recovery Open(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                var running = new FileStream(Path.Combine(folder, "running"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                foreach (string old in Directory.GetFiles(folder, "*.txt").Where(file => File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-KeepDays)))
                    File.Delete(old);
                return new Recovery(folder, running);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        /// <summary>The gradebook that was open when the app was interrupted, or null.</summary>
        public RecoveryRecord Latest()
            => Directory.GetFiles(folder, "*.txt").OrderByDescending(File.GetLastWriteTimeUtc).Select(ReadFile)
                .FirstOrDefault(record => record != null && !record.WasOffered);

        public RecoveryRecord Find(string filePath) => ReadFile(PathFor(filePath));

        public void Write(RecoveryRecord record)
        {
            string path = PathFor(record.FilePath), temp = path + ".tmp";
            Durable.Write(temp, Encoding.UTF8.GetBytes(record.Write()));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        public void Remove(string filePath) => File.Delete(PathFor(filePath));

        public void Dispose() => running.Dispose();

        private static RecoveryRecord ReadFile(string path)
        {
            try { return File.Exists(path) ? RecoveryRecord.Read(File.ReadAllText(path, Encoding.UTF8)) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        private string PathFor(string filePath)
        {
            using (var sha = SHA256.Create())
                return Path.Combine(folder, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(filePath)), 0, 12).Replace("-", "") + ".txt");
        }
    }

    internal static class Durable
    {
        /// <summary>Returns only when the content has reached the disk, so that it survives a power cut.</summary>
        public static void Write(string path, byte[] content)
        {
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(content, 0, content.Length);
                stream.Flush(true);
            }
        }
    }
}
