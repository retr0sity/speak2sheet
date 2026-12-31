using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    /// <summary>Formats other than Excel's own. Only the edited cell may change.</summary>
    public class FileFormatTests : GradebookTestBase
    {
        private const string Csv = "ΑΜ;Ονοματεπώνυμο;Βαθμός\r\n00459;\"ΠΑΠΑΔΑΚΗΣ; ΠΕΤΡΟΣ\";\r\n00460;ΔΗΜΟΥ ΕΛΕΝΗ;6,5\r\n\r\n00461;\"ΝΙΚΟΛΑΟΥ \"\"Μ\"\"\"";

        private const string OpenDocument = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<office:document-content xmlns:office=""urn:oasis:names:tc:opendocument:xmlns:office:1.0"" xmlns:table=""urn:oasis:names:tc:opendocument:xmlns:table:1.0"" xmlns:text=""urn:oasis:names:tc:opendocument:xmlns:text:1.0"" xmlns:of=""urn:oasis:names:tc:opendocument:xmlns:of:1.2"" office:version=""1.3""><office:body><office:spreadsheet><table:table table:name=""Grades""><table:table-column table:number-columns-repeated=""3""/><table:table-header-rows><table:table-row><table:table-cell office:value-type=""string""><text:p>ΑΜ</text:p></table:table-cell><table:table-cell office:value-type=""string""><text:p>Όνομα</text:p></table:table-cell><table:table-cell office:value-type=""string""><text:p>Βαθμός</text:p></table:table-cell></table:table-row></table:table-header-rows><table:table-row><table:table-cell office:value-type=""string""><text:p>00459</text:p></table:table-cell><table:table-cell office:value-type=""string""><office:annotation><text:p>note</text:p></office:annotation><text:p>ΠΑΠΑΔΑΚΗΣ<text:s/><text:span>ΠΕΤΡΟΣ</text:span></text:p></table:table-cell><table:table-cell table:style-name=""ce1"" table:number-columns-repeated=""1022""/></table:table-row><table:table-row table:number-rows-repeated=""3""><table:table-cell/><table:table-cell/><table:table-cell office:value-type=""float"" office:value=""6.5""><text:p>6,50</text:p></table:table-cell></table:table-row><table:table-row table:number-rows-repeated=""2""><table:table-cell table:number-columns-repeated=""1024""/></table:table-row><table:table-row><table:table-cell table:number-columns-repeated=""2""/><table:table-cell table:formula=""of:=AVERAGE([.C2:.C5])"" office:value-type=""float"" office:value=""6.5""><text:p>6,50</text:p></table:table-cell></table:table-row><table:table-row table:number-rows-repeated=""1048568""><table:table-cell table:number-columns-repeated=""1024""/></table:table-row></table:table></office:spreadsheet></office:body></office:document-content>";

        private string Write(string name, byte[] content)
        {
            string path = Path.Combine(Folder, name);
            File.WriteAllBytes(path, content);
            return path;
        }

        private string WriteOpenDocument(string extraEntry = null, string extraText = "")
        {
            string path = Path.Combine(Folder, "grades.ods");
            using (var stream = File.Create(path))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                void Add(string name, string text)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) writer.Write(text);
                }
                Add("mimetype", "application/vnd.oasis.opendocument.spreadsheet");
                Add("content.xml", OpenDocument);
                Add("styles.xml", "<styles/>");
                if (extraEntry != null) Add(extraEntry, extraText);
            }
            return path;
        }

        private static string ReadEntry(string path, string name)
        {
            using (var zip = ZipFile.OpenRead(path))
            using (var reader = new StreamReader(zip.GetEntry(name).Open())) return reader.ReadToEnd();
        }

        [TestCase(65001)]
        [TestCase(1253)] // what Excel writes on a Greek computer
        [TestCase(1200)]
        public void CsvKeepsEverythingButTheEditedCell(int codePage)
        {
            Gradebook.Load(FilePath); // makes the old encodings known
            var encoding = Encoding.GetEncoding(codePage);
            byte[] Bytes(string text) => encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();
            string path = Write("grades.csv", Bytes(Csv));

            var book = Gradebook.Load(path);
            Assert.AreEqual("ΠΑΠΑΔΑΚΗΣ; ΠΕΤΡΟΣ", book.GetText(1, NameColumn));
            Assert.AreEqual("ΝΙΚΟΛΑΟΥ \"Μ\"", book.GetText(4, NameColumn));
            Assert.AreEqual(EditOutcome.Applied, book.Edit(1, GradeColumn, "7.5", true));
            Assert.AreEqual(EditOutcome.Applied, book.Edit(4, GradeColumn, "8", true));
            book.Save();
            CollectionAssert.AreEqual(Bytes(Csv.Replace("ΠΕΤΡΟΣ\";", "ΠΕΤΡΟΣ\";7,5") + ";8"), File.ReadAllBytes(path));

            book.Undo();
            book.Undo();
            book.Save();
            CollectionAssert.AreEqual(Bytes(Csv), File.ReadAllBytes(path));
        }

        [TestCase("id,name,grade\n1,A,\n2,B,6.5\n", "id,name,grade\n1,A,7.5\n2,B,6.5\n")]
        [TestCase("id\tname\tgrade\n1\tA\t\n2\tB\t6,5\n", "id\tname\tgrade\n1\tA\t7,5\n2\tB\t6,5\n")]
        [TestCase("id;name;grade\n1;A;\n2;B;6.5\n", "id;name;grade\n1;A;7.5\n2;B;6.5\n")]
        [TestCase("id;name, first;grade\n1;A, B;\n2;C, D;\n", "id;name, first;grade\n1;A, B;7,5\n2;C, D;\n")]
        public void CsvRecognisesSeparatorAndDecimalSign(string before, string after)
        {
            string path = Write("grades.csv", Encoding.UTF8.GetBytes(before));
            var book = Gradebook.Load(path);
            Assert.AreEqual(3, book.ColumnCount);
            book.Edit(1, GradeColumn, "7.5", true);
            book.Save();
            Assert.AreEqual(after, File.ReadAllText(path));
        }

        [Test]
        public void CsvNeverLosesLettersItsEncodingLacks()
        {
            Gradebook.Load(FilePath); // makes the old encodings known
            string path = Write("grades.csv", Encoding.GetEncoding(1253).GetBytes(Csv));
            var book = Gradebook.Load(path);
            book.Edit(1, NameColumn, "Şahin", false);
            book.Save();
            Assert.AreEqual("Şahin", Gradebook.Load(path).GetText(1, NameColumn));
            Assert.AreEqual("ΔΗΜΟΥ ΕΛΕΝΗ", Gradebook.Load(path).GetText(2, NameColumn));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OpenDocumentIsReadEditedAndSaved(bool zipped)
        {
            string path = zipped ? WriteOpenDocument() : Write("grades.fods", Encoding.UTF8.GetBytes(OpenDocument));
            string Content() => zipped ? ReadEntry(path, "content.xml") : File.ReadAllText(path);

            var book = Gradebook.Load(path);
            Assert.AreEqual(8, book.RowCount);
            Assert.AreEqual(3, book.ColumnCount);
            Assert.AreEqual("ΠΑΠΑΔΑΚΗΣ ΠΕΤΡΟΣ", book.GetText(1, NameColumn));

            book.Edit(1, GradeColumn, "7.5", true);
            book.Edit(3, GradeColumn, "9", true); // the middle one of three equal rows
            book.Edit(5, NameColumn, "ΝΕΑ", false);
            book.Edit(1, IdColumn, "00500", false);
            book.Save();

            var saved = Gradebook.Load(path);
            Assert.AreEqual(8, saved.RowCount);
            CollectionAssert.AreEqual(new[] { 7.5, 6.5, 9, 6.5 }.Select(n => n.ToString()), saved.GetColumn(GradeColumn, 1).Take(4));
            Assert.AreEqual("ΝΕΑ", saved.GetText(5, NameColumn));
            Assert.AreEqual("", saved.GetText(6, NameColumn));
            Assert.AreEqual("00500", saved.GetText(1, IdColumn));
            StringAssert.Contains("table:formula=\"of:=AVERAGE([.C2:.C5])\"><text:p>6,50</text:p>", Content(), "to be calculated again");
            StringAssert.Contains("<office:annotation><text:p>note</text:p></office:annotation>", Content());
            StringAssert.Contains("table:style-name=\"ce1\" table:number-columns-repeated=\"1021\"", Content());
            if (!zipped) return;
            Assert.AreEqual("<styles/>", ReadEntry(path, "styles.xml"));
            using (var zip = ZipFile.OpenRead(path)) Assert.AreEqual("mimetype", zip.Entries[0].FullName);
        }

        [Test]
        public void OpenDocumentUndoRestoresContentAndType()
        {
            var book = Gradebook.Load(WriteOpenDocument());
            var before = Enumerable.Range(0, book.RowCount).Select(r => book.GetText(r, GradeColumn)).ToList();
            book.Edit(2, GradeColumn, "ΑΠΩΝ", true);
            book.Edit(7, GradeColumn, "5", true);
            book.Edit(2, GradeColumn, "", true);
            while (book.Undo()) { }
            book.Save();
            var saved = Gradebook.Load(book.FilePath);
            CollectionAssert.AreEqual(before.Take(7), saved.GetColumn(GradeColumn, 0).Take(7));
            StringAssert.Contains("of:=AVERAGE", ReadEntry(book.FilePath, "content.xml"));
        }

        [TestCase("grades.xls")]
        [TestCase("formula.xlsx")]
        public void ShowsTheTextThatAFormulaGives(string name)
        {
            var workbook = name.EndsWith(".xls") ? (IWorkbook)new HSSFWorkbook() : new XSSFWorkbook();
            string path = CreateFile(name, workbook);
            var cell = workbook.GetSheetAt(0).GetRow(Ungraded).CreateCell(3);
            cell.SetCellFormula("IF(1>0,\"ΝΑΙ\",\"ΟΧΙ\")");
            workbook.GetCreationHelper().CreateFormulaEvaluator().EvaluateFormulaCell(cell);
            using (var stream = File.Create(path)) workbook.Write(stream, true);
            Assert.AreEqual("ΝΑΙ", Gradebook.Load(path).GetText(Ungraded, 3));
        }

        [TestCase("grades.xls")]
        [TestCase("formula.xlsx")]
        public void SavesCurrentFormulaResults(string name)
        {
            string path = CreateFile(name, name.EndsWith(".xls") ? (IWorkbook)new HSSFWorkbook() : new XSSFWorkbook());
            var book = Gradebook.Load(path);
            book.Edit(Ungraded, GradeColumn, "9.5", true);
            book.Save();
            Assert.AreEqual(8.0, ReadCell(path, Average, GradeColumn).NumericCellValue);
            Assert.AreEqual("AVERAGE(C2:C4)", ReadCell(path, Average, GradeColumn).CellFormula);
            book.Undo();
            book.Save();
            Assert.AreEqual(6.5, ReadCell(path, Average, GradeColumn).NumericCellValue);
        }

        [TestCase("grades.xls")]
        [TestCase("formula.xlsx")]
        public void ShowsFormulaResultsRightAfterAChange(string name)
        {
            var workbook = name.EndsWith(".xls") ? (IWorkbook)new HSSFWorkbook() : new XSSFWorkbook();
            string path = CreateFile(name, workbook);
            var row = workbook.GetSheetAt(0).GetRow(Ungraded);
            row.CreateCell(3).SetCellFormula("IF(C2=\"\",\"\",IF(C2>=5,\"Πέρασε\",\"Κόπηκε\"))");
            row.CreateCell(4).SetCellFormula("DATE(2026,1,C2)");
            var date = workbook.CreateCellStyle();
            date.DataFormat = 14;
            row.GetCell(4).CellStyle = date;
            row.CreateCell(5).SetCellFormula("1/C2");
            workbook.GetCreationHelper().CreateFormulaEvaluator().EvaluateAll();
            using (var stream = File.Create(path)) workbook.Write(stream, true);

            var book = Gradebook.Load(path);
            Assert.AreEqual("", book.GetText(Ungraded, 3));
            book.Edit(Ungraded, GradeColumn, "4", true);
            Assert.AreEqual("Κόπηκε", book.GetText(Ungraded, 3));
            Assert.AreEqual(5.25.ToString(), book.GetText(Average, GradeColumn));
            Assert.AreEqual(new System.DateTime(2026, 1, 4).ToString(), book.GetText(Ungraded, 4));
            Assert.AreEqual(0.25.ToString(), book.GetText(Ungraded, 5));

            book.Save();
            var saved = Gradebook.Load(path);
            for (int column = 0; column < book.ColumnCount; column++)
                CollectionAssert.AreEqual(saved.GetColumn(column, 0), book.GetColumn(column, 0), "as after opening it again");

            book.Edit(Ungraded, GradeColumn, "5", true);
            Assert.AreEqual("Πέρασε", book.GetText(Ungraded, 3));
            book.Undo();
            Assert.AreEqual("Κόπηκε", book.GetText(Ungraded, 3));
            book.Undo();
            Assert.AreEqual("", book.GetText(Ungraded, 3));
            Assert.AreEqual("", book.GetText(Ungraded, 5), "a division by zero");
        }

        [Test]
        public void UndoBringsAnOverwrittenFormulaBack()
        {
            var book = Gradebook.Load(FilePath);
            book.Edit(Ungraded, GradeColumn, "9.5", true);
            book.Edit(Average, GradeColumn, "3", true);
            book.Undo();
            Assert.AreEqual("8", book.GetText(Average, GradeColumn));
            book.Undo();
            Assert.AreEqual(6.5.ToString(), book.GetText(Average, GradeColumn));
        }

        [Test]
        public void FormulasItDoesNotKnowKeepTheirResult()
        {
            var workbook = new XSSFWorkbook();
            string path = CreateFile("formula.xlsx", workbook);
            var cell = workbook.GetSheetAt(0).GetRow(NumericGrade).CreateCell(3);
            cell.SetCellFormula("BAHTTEXT(C3)");
            cell.SetCellValue("text");
            using (var stream = File.Create(path)) workbook.Write(stream, true);

            var book = Gradebook.Load(path);
            book.Edit(Ungraded, GradeColumn, "9.5", true);
            book.Save();
            Assert.AreEqual("text", ReadCell(path, NumericGrade, 3).StringCellValue);
            Assert.AreEqual(8.0, ReadCell(path, Average, GradeColumn).NumericCellValue);
        }

        [Test]
        public void MacroWorkbooksKeepTheirMacros()
        {
            byte[] macros = Enumerable.Range(0, 500).Select(i => (byte)i).ToArray();
            var workbook = new XSSFWorkbook(XSSFWorkbookType.XLSM);
            workbook.SetVBAProject(new MemoryStream(macros));
            string path = CreateFile("grades.xlsm", workbook);

            var book = Gradebook.Load(path);
            book.Edit(Ungraded, GradeColumn, "8", true);
            book.Save();

            Assert.AreEqual(8.0, ReadCell(path, Ungraded, GradeColumn).NumericCellValue);
            using (var zip = ZipFile.OpenRead(path))
            using (var stream = zip.GetEntry("xl/vbaProject.bin").Open())
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                CollectionAssert.AreEqual(macros, copy.ToArray());
            }
            StringAssert.Contains("application/vnd.ms-excel.sheet.macroEnabled.main+xml", ReadEntry(path, "[Content_Types].xml"));
        }

        [Test]
        public void RefusesWhatItCannotEdit()
        {
            void Refuses(string path) => Assert.Throws<InvalidDataException>(() => Gradebook.Load(path), Path.GetFileName(path));
            string Zip(string name, string entry)
            {
                string path = Path.Combine(Folder, name);
                using (var stream = File.Create(path))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    zip.CreateEntry("[Content_Types].xml");
                    zip.CreateEntry(entry);
                }
                return path;
            }

            Refuses(Zip("binary.xlsb", "xl/workbook.bin"));
            Refuses(Write("page.xls", Encoding.UTF8.GetBytes("<html><table><tr><td>1</td></tr></table></html>")));
            Refuses(Write("page2.xls", Encoding.UTF8.GetBytes("<html><br></html>")));
            Refuses(Write("picture.csv", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 13 }));
            Refuses(WriteOpenDocument("META-INF/manifest.xml", "<manifest:encryption-data/>"));
        }

        [Test]
        public void GoesByTheContentAndNotTheName()
        {
            string path = Write("export.xls", Encoding.UTF8.GetBytes(Csv));
            Assert.AreEqual("6,5", Gradebook.Load(path).GetText(2, GradeColumn));
        }
    }
}
