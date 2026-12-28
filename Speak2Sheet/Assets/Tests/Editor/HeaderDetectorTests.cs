using System.IO;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class HeaderDetectorTests : GradebookTestBase
    {
        private GradebookLayout Detect(params string[][] rows) => HeaderDetector.Detect(Load(rows));

        private Gradebook Load(params string[][] rows)
        {
            var workbook = new XSSFWorkbook();
            var sheet = workbook.CreateSheet("Grades");
            for (int r = 0; r < rows.Length; r++)
            {
                var row = sheet.CreateRow(r);
                for (int c = 0; c < rows[r].Length; c++)
                    if (rows[r][c] != "") row.CreateCell(c).SetCellValue(rows[r][c]);
            }
            string path = Path.Combine(Folder, "headers.xlsx");
            using (var stream = File.Create(path)) workbook.Write(stream, true);
            return Gradebook.Load(path);
        }

        private static void AssertLayout(GradebookLayout layout, int? row, int? id, int? name, int? grade)
        {
            Assert.AreEqual(row, layout.HeaderRow, "header row");
            Assert.AreEqual(id, layout.IdColumn, "ID column");
            Assert.AreEqual(name, layout.NameColumn, "name column");
            Assert.AreEqual(grade, layout.GradeColumn, "grade column");
        }

        [Test]
        public void ReadsTheUniversityExport()
            => AssertLayout(Detect(
                new[] { "ΒΑΘΜΟΛΟΓΙΟ Εξόρυξη Γνώσης και Συστήματα Λήψης Αποφάσεων (Ε705) ΣΕΠΤΕΜΒΡΙΟΣ" },
                new[] { "Αριθμός Μητρώου", "Ονοματεπώνυμο", "Ακαδημαϊκό E-mail", "ΑΓΜ", "Περίοδος δήλωσης", "Τμήμα Τάξης", "Κλίμακα βαθμολόγησης", "Βαθμολογία" },
                new[] { "00001", "ΔΗΜΟΥ ΕΛΕΝΗ", "", "3120001", "", "", "0-10", "" }), 1, 3, 1, 7);

        [Test]
        public void SkipsAnIdColumnWithoutData()
            => AssertLayout(Detect(
                new[] { "ΑΓΜ", "Α.Μ.", "Ονοματεπώνυμο", "Βαθμός" },
                new[] { "", "00001", "ΔΗΜΟΥ ΕΛΕΝΗ", "" }), 0, 1, 2, 3);

        [Test]
        public void ReadsEnglishTitles()
            => AssertLayout(Detect(
                new[] { "Student_ID:", "First name", "Last name", "Grade (0-10)" },
                new[] { "1", "Eleni", "Dimou", "" }), 0, 0, 2, 3);

        [TestCase("ΑΜ", "Επώνυμο", "Όνομα", 1, 2)]
        [TestCase("ID", "First name", "Last name", 2, 1)]
        [TestCase("ID", "Surname", "Name", 1, 2)]
        [TestCase("ΑΜ", "Επώνυμο", "Όνομα πατρός", 1, null)]
        [TestCase("ΑΜ", "Ονοματεπώνυμο", "Όνομα", 1, null)]
        public void FindsFirstNamesNextToSurnames(string id, string second, string third, int name, int? firstName)
        {
            var book = Load(new[] { id, second, third, "Grade" }, new[] { "1", "Α", "Β", "" });
            Assert.AreEqual(name, HeaderDetector.Detect(book).NameColumn);
            Assert.AreEqual(firstName, HeaderDetector.FirstNameColumn(book, 0, name));
        }

        [Test]
        public void PrefersTheFinalGrade()
            => AssertLayout(Detect(
                new[] { "ΑΜ", "Επώνυμο", "Βαθμός Εργασίας", "Τελικός Βαθμός" },
                new[] { "1", "ΔΗΜΟΥ", "8", "" }), 0, 0, 1, 3);

        [Test]
        public void DoesNotGuessBetweenGradeColumns()
        {
            var layout = Detect(
                new[] { "ΑΜ", "Επώνυμο", "Βαθμός Α", "Βαθμός Β" },
                new[] { "1", "ΔΗΜΟΥ", "", "" });
            AssertLayout(layout, 0, 0, 1, null);
            Assert.IsFalse(layout.IsComplete);
        }

        [Test]
        public void FindsNothingWithoutHeaders()
            => AssertLayout(Detect(
                new[] { "ΔΗΜΟΥ ΕΛΕΝΗ", "7" },
                new[] { "ΝΙΚΟΛΑΟΥ ΜΑΡΙΑ", "8" }), null, null, null, null);
    }
}
