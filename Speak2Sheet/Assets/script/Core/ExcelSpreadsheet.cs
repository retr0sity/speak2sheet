using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExcelDataReader;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;

namespace Speak2Sheet
{
    /// <summary>.xlsx, .xlsm and .xls files.</summary>
    internal sealed class ExcelSpreadsheet : Spreadsheet
    {
        private readonly IWorkbook workbook;
        private readonly ISheet sheet;
        private bool edited; // since it was last saved

        public ExcelSpreadsheet(byte[] bytes)
        {
            using (var reader = ExcelReaderFactory.CreateReader(new MemoryStream(bytes)))
            {
                var tables = reader.AsDataSet(new ExcelDataSetConfiguration
                {
                    UseColumnDataType = false,
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false }
                }).Tables;
                if (tables.Count == 0) throw new InvalidDataException("The file has no worksheets.");
                Table = tables[0];
            }
            workbook = WorkbookFactory.Create(new MemoryStream(bytes));
            sheet = workbook.GetSheetAt(0);

            // LibreOffice stores 0 in .xls files for a formula that gives text
            if (!(workbook is HSSFWorkbook)) return;
            var formulas = Formulas(sheet).Where(c => c.RowIndex < Table.Rows.Count && c.ColumnIndex < Table.Columns.Count).ToList();
            Calculate(formulas.Where(c => c.CachedFormulaResultType == CellType.Numeric && c.NumericCellValue == 0));
            foreach (var cell in formulas.Where(c => c.CachedFormulaResultType == CellType.String))
                Table.Rows[cell.RowIndex][cell.ColumnIndex] = cell.StringCellValue;
        }

        private static IEnumerable<ICell> Formulas(ISheet sheet)
            => sheet.Cast<IRow>().SelectMany(row => row).Where(c => c.CellType == CellType.Formula && !c.IsPartOfArrayFormulaGroup);

        /// <summary>Updates the stored results. A formula that is not understood here keeps its old one,
        /// and so do the last ones in huge sheets, because saving must not hold up grading.</summary>
        private void Calculate(IEnumerable<ICell> formulas)
        {
            var evaluator = workbook.GetCreationHelper().CreateFormulaEvaluator();
            var time = Stopwatch.StartNew();
            foreach (var cell in formulas.TakeWhile(_ => time.ElapsedMilliseconds < 500))
                try { evaluator.EvaluateFormulaCell(cell); }
                catch (Exception) { } // the evaluator throws many kinds for functions and links it does not know
        }

        public override bool IsText(int row, int column) => sheet.GetRow(row)?.GetCell(column)?.CellType == CellType.String;

        public override HashSet<(int row, int column)> FormulaCells()
            => new HashSet<(int, int)>(sheet.Cast<IRow>().SelectMany(row => row).Where(c => c.CellType == CellType.Formula).Select(c => (c.RowIndex, c.ColumnIndex)));

        public override Action Write(int row, int column, object value)
        {
            var sheetRow = sheet.GetRow(row) ?? sheet.CreateRow(row);
            var restore = CaptureCell(sheetRow, column);
            WriteCell(sheetRow, column, value);
            sheet.ForceFormulaRecalculation = true; // Excel then calculates averages etc. again when it opens the file
            edited = true;
            return () => { restore(); edited = true; };
        }

        public override byte[] ToBytes()
        {
            // LibreOffice shows the stored results of .xlsx files
            if (edited) Calculate(Enumerable.Range(0, workbook.NumberOfSheets).SelectMany(i => Formulas(workbook.GetSheetAt(i))));
            edited = false;
            using (var stream = new MemoryStream())
            {
                workbook.Write(stream, true);
                return stream.ToArray();
            }
        }

        private static void WriteCell(IRow row, int column, object value)
        {
            var cell = row.GetCell(column);
            if (cell != null && cell.CellType == CellType.Formula)
            {
                // Setting a value on a formula cell would keep the formula, so start from a fresh cell.
                var style = cell.CellStyle;
                row.RemoveCell(cell);
                cell = row.CreateCell(column);
                cell.CellStyle = style;
            }
            cell = cell ?? row.CreateCell(column);

            if (value is double number) cell.SetCellValue(number);
            else if (value is string text) cell.SetCellValue(text);
            else cell.SetCellType(CellType.Blank);
        }

        /// <summary>Remembers a cell's exact content and returns the action that puts it back.</summary>
        private static Action CaptureCell(IRow row, int column)
        {
            var cell = row.GetCell(column);
            if (cell == null)
                return () =>
                {
                    var added = row.GetCell(column);
                    if (added != null) row.RemoveCell(added);
                };

            switch (cell.CellType)
            {
                case CellType.Numeric:
                    double number = cell.NumericCellValue;
                    return () => row.GetCell(column).SetCellValue(number);
                case CellType.String:
                    var text = cell.RichStringCellValue;
                    return () => row.GetCell(column).SetCellValue(text);
                case CellType.Boolean:
                    bool flag = cell.BooleanCellValue;
                    return () => row.GetCell(column).SetCellValue(flag);
                case CellType.Formula:
                    string formula = cell.CellFormula;
                    return () => row.GetCell(column).SetCellFormula(formula);
                case CellType.Error:
                    byte error = cell.ErrorCellValue;
                    return () => row.GetCell(column).SetCellErrorValue(error);
                default:
                    return () => row.GetCell(column).SetCellType(CellType.Blank);
            }
        }
    }
}
