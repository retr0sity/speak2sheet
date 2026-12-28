using NPOI.SS.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class GradebookEditTests : GradebookTestBase
    {
        [TestCase("7,5", 7.5)]
        [TestCase("7.5", 7.5)]
        [TestCase(" 10 ", 10.0)]
        [TestCase("0", 0.0)]
        public void SavesTypedGradeAsNumber(string typed, double expected)
        {
            var book = Gradebook.Load(FilePath);
            Assert.AreEqual(EditOutcome.Applied, book.Edit(Ungraded, GradeColumn, typed, true));
            book.Save();

            var cell = ReadCell(FilePath, Ungraded, GradeColumn);
            Assert.AreEqual(CellType.Numeric, cell.CellType);
            Assert.AreEqual(expected, cell.NumericCellValue);
            Assert.AreEqual(expected.ToString(), book.GetText(Ungraded, GradeColumn), "the grid must show what was saved");
        }

        [TestCase("75")]
        [TestCase("10,5")]
        [TestCase("-1")]
        [TestCase("7.5.1")]
        [TestCase("7,555")]
        public void RejectsInvalidGrade(string typed)
        {
            var book = Gradebook.Load(FilePath);
            Assert.AreEqual(EditOutcome.Rejected, book.Edit(NumericGrade, GradeColumn, typed, true));
            Assert.AreEqual(6.5.ToString(), book.GetText(NumericGrade, GradeColumn));
            Assert.IsFalse(book.CanUndo);
        }

        [Test]
        public void GradeColumnAcceptsRemarksAndClearing()
        {
            var book = Gradebook.Load(FilePath);
            Assert.AreEqual(EditOutcome.Applied, book.Edit(Ungraded, GradeColumn, "ΑΠΩΝ", true));
            Assert.AreEqual(EditOutcome.Applied, book.Edit(NumericGrade, GradeColumn, "", true));
            book.Save();
            Assert.AreEqual("ΑΠΩΝ", ReadCell(FilePath, Ungraded, GradeColumn).StringCellValue);
            Assert.AreEqual(CellType.Blank, ReadCell(FilePath, NumericGrade, GradeColumn).CellType);
        }

        [Test]
        public void KeepsLeadingZerosInIds()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, IdColumn, "00777", false);
            book.Save();
            Assert.AreEqual("00777", ReadCell(FilePath, Ungraded, IdColumn).StringCellValue);
        }

        [Test]
        public void UnchangedTextIsNotAnEdit()
        {
            var book = Gradebook.Load(FilePath);
            Assert.AreEqual(EditOutcome.Unchanged, book.Edit(NumericGrade, IdColumn, "00460", false));
            Assert.IsFalse(book.CanUndo);
        }

        [Test]
        public void CanGradeIntoAColumnTheFileDoesNotHaveYet()
        {
            var book = Gradebook.Load(FilePath);
            Assert.AreEqual(EditOutcome.Applied, book.Edit(Ungraded, 7, "8", true));
            Assert.AreEqual("8", book.GetText(Ungraded, 7));
            Assert.IsTrue(book.Undo());
            Assert.AreEqual("", book.GetText(Ungraded, 7));
        }
    }
}
