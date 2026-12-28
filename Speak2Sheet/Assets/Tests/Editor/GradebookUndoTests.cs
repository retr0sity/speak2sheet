using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class GradebookUndoTests : GradebookTestBase
    {
        [TestCase(true)]
        [TestCase(false)]
        public void UndoRestoresContentAndType(bool xlsx)
        {
            string path = xlsx ? FilePath : CreateFile("old.xls", new HSSFWorkbook());
            var book = Gradebook.Load(path);
            foreach (int row in new[] { Ungraded, NumericGrade, TextGrade, Average })
                book.Edit(row, GradeColumn, "9", true);
            book.Save();
            Assert.AreEqual(9.0, ReadCell(path, Average, GradeColumn).NumericCellValue);

            while (book.Undo()) { }
            book.Save();

            var ungraded = ReadCell(path, Ungraded, GradeColumn);
            Assert.IsTrue(ungraded == null || ungraded.CellType == CellType.Blank);
            Assert.AreEqual(CellType.Numeric, ReadCell(path, NumericGrade, GradeColumn).CellType);
            Assert.AreEqual(6.5, ReadCell(path, NumericGrade, GradeColumn).NumericCellValue);
            Assert.AreEqual("ΑΠΩΝ", ReadCell(path, TextGrade, GradeColumn).StringCellValue);
            Assert.AreEqual("AVERAGE(C2:C4)", ReadCell(path, Average, GradeColumn).CellFormula);
            Assert.AreEqual("", book.GetText(Ungraded, GradeColumn));
        }

        [Test]
        public void UndoesOneEditAtATime()
        {
            var book = Gradebook.Load(FilePath);
            Assert.IsFalse(book.CanUndo);
            book.Edit(Ungraded, GradeColumn, "5", true);
            book.Edit(Ungraded, GradeColumn, "8", true);

            Assert.IsTrue(book.Undo());
            Assert.AreEqual("5", book.GetText(Ungraded, GradeColumn));
            Assert.IsTrue(book.Undo());
            Assert.IsFalse(book.CanUndo);
            Assert.IsFalse(book.Undo());
        }

        [Test]
        public void HistoryStaysWithItsFile()
        {
            Gradebook.Load(FilePath).Edit(Ungraded, GradeColumn, "9", true);
            var other = Gradebook.Load(CreateFile("other.xlsx", new XSSFWorkbook()));
            Assert.IsFalse(other.CanUndo);
        }
    }
}
