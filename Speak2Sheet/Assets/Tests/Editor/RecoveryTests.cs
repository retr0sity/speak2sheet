using System;
using System.IO;
using System.Linq;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class RecoveryTests : GradebookTestBase
    {
        private string Records => Path.Combine(Folder, "records");

        private static RecoveryRecord Note(Gradebook book) => new RecoveryRecord
        {
            FilePath = book.FilePath, Graded = 2, Students = 3, LastStudent = "ΠΑΠΑΔΑΚΗΣ ΠΕΤΡΟΣ", LastGrade = "7.5",
            Unsaved = RecoveryRecord.UnsavedIn(book, IdColumn, NameColumn, GradeColumn)
        };

        /// <summary>As if the computer had turned off: the record comes from the disk, the gradebook from its file.</summary>
        private (Gradebook book, RecoveryRecord record) Restart(Gradebook book)
        {
            using (var recovery = Recovery.Open(Records)) recovery.Write(Note(book));
            using (var recovery = Recovery.Open(Records)) return (Gradebook.Load(FilePath), recovery.Latest());
        }

        [Test]
        public void BringsBackWhatWasNotSaved()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "7.5", true);
            book.Edit(TextGrade, GradeColumn, "", true);
            book.Edit(NumericGrade, NameColumn, "ΔΗΜΟΥ\tΕΛΕΝΗ \\ \"Α\"", false);

            var (again, record) = Restart(book);
            Assert.AreEqual(FilePath, record.FilePath);
            Assert.AreEqual((2, 3, "ΠΑΠΑΔΑΚΗΣ ΠΕΤΡΟΣ", "7.5"), (record.Graded, record.Students, record.LastStudent, record.LastGrade));
            Assert.IsEmpty(record.Restore(again, IdColumn, NameColumn));
            Assert.AreEqual("7.5", again.GetText(Ungraded, GradeColumn));
            Assert.AreEqual("", again.GetText(TextGrade, GradeColumn));
            Assert.AreEqual("ΔΗΜΟΥ\tΕΛΕΝΗ \\ \"Α\"", again.GetText(NumericGrade, NameColumn));
            Assert.IsTrue(again.HasUnsavedChanges);
            Assert.IsTrue(again.CanUndo);
        }

        [Test]
        public void OnlyKeepsWhatTheFileDoesNotHave()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "5", true);
            book.Save();
            Assert.IsEmpty(Note(book).Unsaved);

            book.Undo(); // takes back a grade that was saved
            var cell = Note(book).Unsaved.Single();
            Assert.AreEqual(("5", ""), (cell.InFile, cell.Text));

            book.Edit(Ungraded, GradeColumn, "5", true);
            Assert.IsEmpty(Note(book).Unsaved, "the same as in the file again");
        }

        [Test]
        public void FindsStudentsInASortedFile()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "9", true);

            var sorted = Gradebook.Load(FilePath);
            foreach (int column in new[] { IdColumn, NameColumn, GradeColumn })
            {
                string first = sorted.GetText(Ungraded, column), second = sorted.GetText(NumericGrade, column);
                sorted.Edit(Ungraded, column, second, false);
                sorted.Edit(NumericGrade, column, first, false);
            }
            sorted.Save();

            var (again, record) = Restart(book);
            Assert.IsEmpty(record.Restore(again, IdColumn, NameColumn));
            Assert.AreEqual("6.5", again.GetText(Ungraded, GradeColumn));
            Assert.AreEqual("9", again.GetText(NumericGrade, GradeColumn));
        }

        [Test]
        public void NeverReplacesWhatSomebodyElseWrote()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "9", true);
            book.Edit(NumericGrade, GradeColumn, "8", true);
            book.Edit(TextGrade, GradeColumn, "4", true);

            var elsewhere = Gradebook.Load(FilePath);
            elsewhere.Edit(Ungraded, GradeColumn, "3", true);
            elsewhere.Edit(NumericGrade, GradeColumn, "8", true);
            elsewhere.Edit(TextGrade, NameColumn, "ΑΛΛΟΣ", false);
            elsewhere.Save();

            var (again, record) = Restart(book);
            CollectionAssert.AreEqual(new[] { "9", "4" }, record.Restore(again, IdColumn, NameColumn).Select(cell => cell.Text));
            Assert.AreEqual("3", again.GetText(Ungraded, GradeColumn));
            Assert.AreEqual("ΑΠΩΝ", again.GetText(TextGrade, GradeColumn));
            Assert.IsFalse(again.HasUnsavedChanges);
        }

        [Test]
        public void RemembersTheLatestUntilItIsClosedOrDeclined()
        {
            string other = CreateFile("other.xlsx", new XSSFWorkbook());
            using (var recovery = Recovery.Open(Records))
            {
                Assert.IsNull(recovery.Latest());
                recovery.Write(Note(Gradebook.Load(FilePath)));
                recovery.Write(Note(Gradebook.Load(other)));
                foreach (string file in Directory.GetFiles(Records, "*.txt"))
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(File.ReadAllText(file).Contains("other.xlsx") ? -1 : -5));

                var latest = recovery.Latest();
                Assert.AreEqual(other, latest.FilePath);
                latest.WasOffered = true;
                recovery.Write(latest);
                Assert.AreEqual(FilePath, recovery.Latest().FilePath);
                Assert.AreEqual(other, recovery.Find(other).FilePath, "still there when that file is opened");

                recovery.Remove(FilePath);
                recovery.Remove(FilePath);
                Assert.IsNull(recovery.Latest());
            }
        }

        [Test]
        public void IgnoresDamagedAndOldRecords()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "9", true);
            using (var recovery = Recovery.Open(Records)) recovery.Write(Note(book));
            string file = Directory.GetFiles(Records, "*.txt").Single(), whole = File.ReadAllText(file);

            using (var recovery = Recovery.Open(Records))
            {
                for (int length = 0; length < whole.Length; length++)
                {
                    File.WriteAllText(file, whole.Substring(0, length));
                    Assert.IsNull(recovery.Latest(), "cut off after " + length);
                }
                File.WriteAllText(file, whole.Replace("\t1\t", "\tx\t"));
                Assert.DoesNotThrow(() => recovery.Latest());
                File.WriteAllText(file, whole);
                Assert.IsNotNull(recovery.Latest());
            }

            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-61));
            using (Recovery.Open(Records)) Assert.IsFalse(File.Exists(file));
        }

        [Test]
        public void LeavesTheRecordsOfARunningAppAlone()
        {
            using (Recovery.Open(Records)) Assert.IsNull(Recovery.Open(Records));
            using (var recovery = Recovery.Open(Records)) Assert.IsNotNull(recovery);
        }
    }
}
