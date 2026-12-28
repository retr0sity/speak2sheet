using System;
using System.IO;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    /// <summary>Gives each test its own folder with a small gradebook of invented students.</summary>
    public abstract class GradebookTestBase
    {
        protected const int IdColumn = 0, NameColumn = 1, GradeColumn = 2;
        protected const int Ungraded = 1, NumericGrade = 2, TextGrade = 3, Average = 4;

        protected string Folder, FilePath;

        [SetUp]
        public void CreateFiles()
        {
            Folder = Path.Combine(Path.GetTempPath(), "speak2sheet-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
            FilePath = CreateFile("grades.xlsx", new XSSFWorkbook());
        }

        [TearDown]
        public void DeleteFiles() => Directory.Delete(Folder, true);

        protected string CreateFile(string name, IWorkbook workbook)
        {
            var sheet = workbook.CreateSheet("Grades");
            void AddRow(string id, string student, Action<ICell> grade)
            {
                var row = sheet.CreateRow(sheet.PhysicalNumberOfRows);
                row.CreateCell(IdColumn).SetCellValue(id);
                row.CreateCell(NameColumn).SetCellValue(student);
                if (grade != null) grade(row.CreateCell(GradeColumn));
            }
            AddRow("ΑΜ", "Ονοματεπώνυμο", c => c.SetCellValue("Βαθμός"));
            AddRow("00459", "ΠΑΠΑΔΑΚΗΣ ΠΕΤΡΟΣ", null);
            AddRow("00460", "ΔΗΜΟΥ ΕΛΕΝΗ", c => c.SetCellValue(6.5));
            AddRow("00461", "ΝΙΚΟΛΑΟΥ ΜΑΡΙΑ", c => c.SetCellValue("ΑΠΩΝ"));
            AddRow("", "", c => c.SetCellFormula("AVERAGE(C2:C4)"));

            string path = Path.Combine(Folder, name);
            using (var stream = File.Create(path)) workbook.Write(stream, true);
            return path;
        }

        protected static ICell ReadCell(string path, int row, int column)
        {
            using (var stream = File.OpenRead(path))
                return WorkbookFactory.Create(stream).GetSheetAt(0).GetRow(row)?.GetCell(column);
        }
    }
}
