using System.IO;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class GradebookSaveTests : GradebookTestBase
    {
        [Test]
        public void SavesRepeatedlyAndKeepsTheFileAsItWasOpened()
        {
            byte[] original = File.ReadAllBytes(FilePath);
            var book = Gradebook.Load(FilePath);
            foreach (string grade in new[] { "5", "8" })
            {
                book.Edit(Ungraded, GradeColumn, grade, true);
                book.Save();
            }

            Assert.AreEqual(8.0, ReadCell(FilePath, Ungraded, GradeColumn).NumericCellValue);
            Assert.AreEqual("ΔΗΜΟΥ ΕΛΕΝΗ", ReadCell(FilePath, NumericGrade, NameColumn).StringCellValue);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(book.BackupPath));
            Assert.AreEqual(2, Directory.GetFiles(Folder).Length, "only the gradebook and its backup");
        }

        [Test]
        public void FailedSaveLeavesTheOriginalAndCanBeRetried()
        {
            byte[] original = File.ReadAllBytes(FilePath);
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "8", true);

            // Excel keeps the file open like this: others may read it but not replace it.
            using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Catch<System.Exception>(() => book.Save());
            CollectionAssert.AreEqual(original, File.ReadAllBytes(FilePath));
            Assert.IsEmpty(Directory.GetFiles(Folder, "*.tmp"));

            book.Save();
            Assert.AreEqual(8.0, ReadCell(FilePath, Ungraded, GradeColumn).NumericCellValue);
        }
    }
}
