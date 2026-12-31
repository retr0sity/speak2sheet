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
            foreach (var cell in formulas.Where(c => c.CachedFormulaResultType == CellType.String)) Show(cell);
        }

        private static IEnumerable<ICell> Formulas(ISheet sheet)
            => sheet.Cast<IRow>().SelectMany(row => row).Where(c => c.CellType == CellType.Formula && !c.IsPartOfArrayFormulaGroup);

        /// <summary>Updates the stored results. A formula that is not understood here keeps its old one,
        /// and so do the last ones in huge sheets, because this must not hold up grading.</summary>
        /// <returns>The cells that have another result now.</returns>
        private List<ICell> Calculate(IEnumerable<ICell> formulas)
        {
            var changed = new List<ICell>();
            var evaluator = workbook.GetCreationHelper().CreateFormulaEvaluator();
            var time = Stopwatch.StartNew();
            foreach (var cell in formulas.TakeWhile(_ => time.ElapsedMilliseconds < 500))
                try
                {
                    object before = Result(cell);
                    evaluator.EvaluateFormulaCell(cell);
                    if (!Equals(before, Result(cell))) changed.Add(cell);
                }
                catch (Exception) { } // the evaluator throws many kinds for functions and links it does not know
            return changed;
        }

        private static object Result(ICell formula)
        {
            switch (formula.CachedFormulaResultType)
            {
                case CellType.Numeric: return formula.NumericCellValue;
                case CellType.String: return formula.StringCellValue;
                case CellType.Boolean: return formula.BooleanCellValue;
                default: return DBNull.Value; // errors are shown as empty cells
            }
        }

        private void Show(ICell formula)
        {
            object result = Result(formula);
            if (result is double number && DateUtil.IsCellDateFormatted(formula)) result = DateUtil.GetJavaDate(number);
            Table.Rows[formula.RowIndex][formula.ColumnIndex] = result;
        }

        public override void Recalculate()
        {
            // Those on other sheets too: LibreOffice shows the stored results of .xlsx files
            var changed = Calculate(Enumerable.Range(0, workbook.NumberOfSheets).SelectMany(i => Formulas(workbook.GetSheetAt(i))));
            foreach (var cell in changed)
                if (cell.Sheet == sheet && cell.RowIndex < Table.Rows.Count && cell.ColumnIndex < Table.Columns.Count) Show(cell);
        }

        public override bool IsText(int row, int column) => sheet.GetRow(row)?.GetCell(column)?.CellType == CellType.String;

        public override Action Write(int row, int column, object value)
        {
            var sheetRow = sheet.GetRow(row) ?? sheet.CreateRow(row);
            var restore = CaptureCell(sheetRow, column);
            WriteCell(sheetRow, column, value);
            sheet.ForceFormulaRecalculation = true; // Excel then calculates averages etc. again when it opens the file
            return restore;
        }

        public override byte[] ToBytes()
        {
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
