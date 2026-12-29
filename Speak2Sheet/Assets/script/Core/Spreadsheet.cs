using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using ICSharpCode.SharpZipLib.Zip;

namespace Speak2Sheet
{
    /// <summary>The first sheet of a file, in the format the file has. Only cells that are written change.</summary>
    internal abstract class Spreadsheet
    {
        // Excel and CSV files need the legacy code pages, which are not registered by default.
        static Spreadsheet() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        /// <summary>The values as they were when the file was opened.</summary>
        public DataTable Table { get; protected set; }

        /// <summary>Whether a cell holds text, so that a number typed there stays text.</summary>
        public abstract bool IsText(int row, int column);

        /// <summary>The cells that are calculated from others.</summary>
        public virtual HashSet<(int row, int column)> FormulaCells() => new HashSet<(int, int)>();

        /// <summary>Writes a double, a string, or DBNull to empty the cell.</summary>
        /// <returns>The action that puts the old content back.</returns>
        public abstract Action Write(int row, int column, object value);

        public abstract byte[] ToBytes();

        /// <summary>Goes by the content, because files are often named wrongly.</summary>
        /// <exception cref="InvalidDataException">The format cannot be edited.</exception>
        public static Spreadsheet Open(byte[] bytes)
        {
            if (StartsWith(bytes, 0xD0, 0xCF, 0x11, 0xE0)) return new ExcelSpreadsheet(bytes);
            if (StartsWith(bytes, (byte)'P', (byte)'K'))
            {
                using (var zip = new ZipFile(new MemoryStream(bytes)))
                {
                    if (zip.GetEntry("content.xml") != null) return new OpenDocumentSpreadsheet(bytes, true);
                    if (zip.GetEntry("[Content_Types].xml") == null || zip.GetEntry("xl/workbook.bin") != null)
                        throw new InvalidDataException("This format cannot be edited.");
                }
                return new ExcelSpreadsheet(bytes);
            }

            string start = TextSpreadsheet.Decode(bytes, out _).TrimStart();
            if (start.StartsWith("<")) return new OpenDocumentSpreadsheet(bytes, false); // or a web page, which it refuses
            return new TextSpreadsheet(bytes);
        }

        private static bool StartsWith(byte[] bytes, params byte[] signature)
            => bytes.Take(signature.Length).SequenceEqual(signature);

        protected static DataTable CreateTable(int columns)
        {
            var table = new DataTable();
            for (int i = 0; i < columns; i++) table.Columns.Add(null, typeof(object));
            return table;
        }
    }
}
