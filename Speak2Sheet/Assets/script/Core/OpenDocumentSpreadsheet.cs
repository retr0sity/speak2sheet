using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ICSharpCode.SharpZipLib.Checksum;
using ICSharpCode.SharpZipLib.Zip;

namespace Speak2Sheet
{
    /// <summary>
    /// The format of LibreOffice and OpenOffice: .ods, a zip file with the cells in content.xml, or .fods, the same as one XML file.
    /// All other parts of the file are kept as they are.
    /// </summary>
    internal sealed class OpenDocumentSpreadsheet : Spreadsheet
    {
        private static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        private static readonly XNamespace Tables = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        private static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
        private static readonly XNamespace Calc = "urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0";
        private static readonly XName Cell = Tables + "table-cell", CoveredCell = Tables + "covered-table-cell";
        private static readonly XName RowsRepeated = Tables + "number-rows-repeated", ColumnsRepeated = Tables + "number-columns-repeated";
        private const int MaxColumns = 16384;

        private readonly byte[] original;
        private readonly bool zipped;
        private readonly XDocument content;
        private readonly XElement sheet;

        public OpenDocumentSpreadsheet(byte[] bytes, bool zipped)
        {
            original = bytes;
            this.zipped = zipped;
            content = ReadContent();
            sheet = content.Root?.Element(Office + "body")?.Element(Office + "spreadsheet")?.Element(Tables + "table")
                ?? throw new InvalidDataException("The file has no worksheets.");

            // Files end with a million empty rows, written as one repeated row
            var rows = new List<object[]>();
            int empty = 0;
            foreach (var row in Rows(sheet))
            {
                var values = ReadRow(row);
                int count = Repeats(row, RowsRepeated);
                if (values.Length == 0) { empty += count; continue; }
                for (; empty > 0; empty--) rows.Add(values.Take(0).ToArray());
                for (int i = 0; i < count; i++) rows.Add(values);
            }
            Table = CreateTable(rows.Select(r => r.Length).DefaultIfEmpty(0).Max());
            foreach (var row in rows) Table.Rows.Add(row);
        }

        private XDocument ReadContent()
        {
            try
            {
                if (!zipped) return XDocument.Load(new MemoryStream(original), LoadOptions.PreserveWhitespace);
                using (var zip = new ZipFile(new MemoryStream(original)))
                {
                    var manifest = zip.GetEntry("META-INF/manifest.xml");
                    if (manifest != null)
                        using (var reader = new StreamReader(zip.GetInputStream(manifest)))
                            if (reader.ReadToEnd().Contains("encryption-data")) throw new InvalidDataException("The file has a password.");
                    using (var stream = zip.GetInputStream(zip.GetEntry("content.xml")))
                        return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
                }
            }
            catch (XmlException e)
            {
                throw new InvalidDataException("This format cannot be edited.", e);
            }
        }

        public override bool IsText(int row, int column)
        {
            var cell = Find(Cells(FindRow(row)), column, ColumnsRepeated, out _);
            return (string)cell?.Attribute(Office + "value-type") == "string";
        }

        public override HashSet<(int row, int column)> FormulaCells()
        {
            var found = new HashSet<(int, int)>();
            int row = 0;
            foreach (var element in Rows(sheet))
            {
                int rows = Math.Min(Repeats(element, RowsRepeated), Table.Rows.Count - row), column = 0;
                foreach (var cell in Cells(element))
                {
                    int columns = Math.Min(Repeats(cell, ColumnsRepeated), Table.Columns.Count - column);
                    if (cell.Attribute(Tables + "formula") != null)
                        for (int r = 0; r < rows; r++)
                            for (int c = 0; c < columns; c++) found.Add((row + r, column + c));
                    column += Math.Max(0, columns);
                }
                row += Math.Max(0, rows);
            }
            return found;
        }

        public override Action Write(int row, int column, object value)
        {
            var cell = Isolate(row, column);
            var old = new XElement(cell);

            cell.Attribute(Tables + "formula")?.Remove();
            cell.Attribute(Tables + "number-matrix-columns-spanned")?.Remove();
            cell.Attribute(Tables + "number-matrix-rows-spanned")?.Remove();
            RemoveValue(cell);
            cell.Elements(Text + "p").Remove();
            if (value is double number)
            {
                string digits = number.ToString("R", CultureInfo.InvariantCulture);
                cell.SetAttributeValue(Office + "value-type", "float");
                cell.SetAttributeValue(Office + "value", digits);
                cell.Add(new XElement(Text + "p", digits));
            }
            else if (value is string text)
            {
                cell.SetAttributeValue(Office + "value-type", "string");
                cell.Add(new XElement(Text + "p", text));
            }

            // Without a stored value a formula is calculated again when the file is opened. Its text stays for display.
            foreach (var formula in content.Descendants().Where(e => e.Attribute(Tables + "formula") != null)) RemoveValue(formula);

            return () =>
            {
                cell.ReplaceAttributes(old.Attributes());
                cell.ReplaceNodes(old.Nodes());
                if (cell.Attribute(Tables + "formula") != null) RemoveValue(cell);
            };
        }

        private static void RemoveValue(XElement cell)
            => cell.Attributes().Where(a => a.Name == Calc + "value-type"
                || a.Name.Namespace == Office && (a.Name.LocalName.EndsWith("value") || a.Name.LocalName is "value-type" or "currency")).Remove();

        public override byte[] ToBytes()
        {
            var xml = new MemoryStream();
            using (var writer = XmlWriter.Create(xml, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None }))
                content.Save(writer);
            if (!zipped) return xml.ToArray();

            var result = new MemoryStream();
            using (var zip = new ZipFile(new MemoryStream(original)))
            using (var output = new ZipOutputStream(result) { UseZip64 = UseZip64.Off })
                foreach (ZipEntry entry in zip) // in the same order: programs recognise the format by the first entry
                {
                    byte[] data = entry.Name == "content.xml" ? xml.ToArray() : Read(zip, entry);
                    var checksum = new Crc32();
                    checksum.Update(data);
                    output.PutNextEntry(new ZipEntry(entry.Name)
                    {
                        DateTime = entry.DateTime,
                        CompressionMethod = entry.CompressionMethod == CompressionMethod.Stored ? CompressionMethod.Stored : CompressionMethod.Deflated,
                        Size = data.Length,
                        Crc = checksum.Value
                    });
                    output.Write(data, 0, data.Length);
                    output.CloseEntry();
                }
            return result.ToArray();
        }

        private static byte[] Read(ZipFile zip, ZipEntry entry)
        {
            var data = new MemoryStream();
            if (!entry.IsDirectory)
                using (var stream = zip.GetInputStream(entry)) stream.CopyTo(data);
            return data.ToArray();
        }

        // --- Rows and cells: one element can stand for many equal ones ---

        /// <summary>Rows can be grouped, but a table inside a cell is not part of the sheet.</summary>
        private static IEnumerable<XElement> Rows(XElement parent)
            => parent.Elements().SelectMany(e => e.Name == Tables + "table-row" ? new[] { e }
                : e.Name == Tables + "table-rows" || e.Name == Tables + "table-header-rows" || e.Name == Tables + "table-row-group" ? Rows(e)
                : Enumerable.Empty<XElement>());

        private static IEnumerable<XElement> Cells(XElement row) => row.Elements().Where(e => e.Name == Cell || e.Name == CoveredCell);

        private static int Repeats(XElement element, XName attribute) => Math.Max(1, (int?)element.Attribute(attribute) ?? 1);

        private static XElement Find(IEnumerable<XElement> elements, int index, XName repeated, out int offset)
        {
            offset = index;
            foreach (var element in elements)
            {
                int count = Repeats(element, repeated);
                if (offset < count) return element;
                offset -= count;
            }
            return null;
        }

        private XElement FindRow(int row) => Find(Rows(sheet), row, RowsRepeated, out _);

        /// <summary>The element of one cell only, split off from its equal neighbours.</summary>
        private XElement Isolate(int row, int column)
        {
            var rowElement = Split(Find(Rows(sheet), row, RowsRepeated, out int offset), offset, RowsRepeated);
            var cell = Find(Cells(rowElement), column, ColumnsRepeated, out offset);
            if (cell == null)
            {
                cell = new XElement(Cell);
                SetRepeats(cell, ColumnsRepeated, offset + 1);
                rowElement.Add(cell);
            }
            return Split(cell, offset, ColumnsRepeated);
        }

        private static XElement Split(XElement element, int offset, XName repeated)
        {
            int after = Repeats(element, repeated) - offset - 1;
            if (offset > 0)
            {
                var copy = new XElement(element);
                SetRepeats(copy, repeated, offset);
                element.AddBeforeSelf(copy);
            }
            if (after > 0)
            {
                var copy = new XElement(element);
                SetRepeats(copy, repeated, after);
                element.AddAfterSelf(copy);
            }
            SetRepeats(element, repeated, 1);
            return element;
        }

        private static void SetRepeats(XElement element, XName repeated, int count)
            => element.SetAttributeValue(repeated, count > 1 ? (object)count : null);

        /// <summary>The values up to the last cell that is not empty.</summary>
        private static object[] ReadRow(XElement row)
        {
            var values = new List<object>();
            int empty = 0;
            foreach (var cell in Cells(row))
            {
                object value = ReadValue(cell);
                int count = Repeats(cell, ColumnsRepeated);
                if (value == DBNull.Value) { empty += count; continue; }
                for (; empty > 0; empty--) values.Add(DBNull.Value);
                for (int i = 0; i < count && values.Count < MaxColumns; i++) values.Add(value);
            }
            return values.ToArray();
        }

        private static object ReadValue(XElement cell)
        {
            string type = (string)cell.Attribute(Office + "value-type");
            if ((type == "float" || type == "percentage" || type == "currency")
                && double.TryParse((string)cell.Attribute(Office + "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                return number;
            string text = string.Join("\n", cell.Elements(Text + "p").Select(ReadText));
            if (text.Length == 0) text = (string)cell.Attribute(Office + "string-value") ?? "";
            return text.Length > 0 ? text : (object)DBNull.Value;
        }

        private static string ReadText(XElement element) => string.Concat(element.Nodes().Select(node =>
            node is XText text ? text.Value
            : !(node is XElement child) || child.Name == Office + "annotation" ? ""
            : child.Name == Text + "s" ? new string(' ', (int?)child.Attribute(Text + "c") ?? 1)
            : child.Name == Text + "tab" ? "\t"
            : child.Name == Text + "line-break" ? "\n"
            : ReadText(child)));
    }
}
