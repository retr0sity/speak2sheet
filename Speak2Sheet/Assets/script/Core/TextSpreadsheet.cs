using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    /// <summary>
    /// CSV and TSV files. They do not say how they are written, so separator, encoding and decimal sign are recognised
    /// and kept. Everything that is not edited stays exactly as it was.
    /// </summary>
    internal sealed class TextSpreadsheet : Spreadsheet
    {
        private sealed class Record
        {
            public List<string> Fields = new List<string>(); // with their quotes
            public string LineEnd = "";
        }

        private readonly Encoding encoding;
        private readonly char separator;
        private readonly string decimalSign;
        private readonly List<Record> records;

        public TextSpreadsheet(byte[] bytes)
        {
            string text = Decode(bytes, out encoding);
            if (text.Contains('\0')) throw new InvalidDataException("This is not a text file.");

            separator = FindSeparator(text);
            records = Parse(text, separator);
            decimalSign = FindDecimalSign();

            Table = CreateTable(records.Select(r => r.Fields.Count).DefaultIfEmpty(0).Max());
            foreach (var record in records) Table.Rows.Add(record.Fields.Select(Unquote).ToArray<object>());
        }

        public override bool IsText(int row, int column) => true;

        public override Action Write(int row, int column, object value)
        {
            var record = records[row];
            var old = record.Fields;
            record.Fields = new List<string>(old);
            while (record.Fields.Count <= column) record.Fields.Add("");
            record.Fields[column] = value is double number
                ? number.ToString(CultureInfo.InvariantCulture).Replace(".", decimalSign)
                : Quote(value as string ?? "");
            return () => record.Fields = old;
        }

        public override byte[] ToBytes()
        {
            string text = string.Concat(records.Select(r => string.Join(separator.ToString(), r.Fields) + r.LineEnd));
            byte[] content = encoding.GetBytes(text);
            // Letters that the old encoding does not have must not turn into question marks
            var used = encoding.GetString(content) == text ? encoding : new UTF8Encoding(true);
            return used.GetPreamble().Concat(used.GetBytes(text)).ToArray();
        }

        /// <summary>Unicode if it is valid, and otherwise the Greek encoding of Windows, which Excel uses for CSV.</summary>
        public static string Decode(byte[] bytes, out Encoding encoding)
        {
            foreach (var unicode in new Encoding[] { new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true) })
            {
                byte[] mark = unicode.GetPreamble();
                if (!bytes.Take(mark.Length).SequenceEqual(mark)) continue;
                encoding = unicode;
                return unicode.GetString(bytes, mark.Length, bytes.Length - mark.Length);
            }
            try
            {
                encoding = new UTF8Encoding(false, true);
                return encoding.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                encoding = Encoding.GetEncoding(1253);
                return encoding.GetString(bytes);
            }
        }

        /// <summary>The one that splits a typical line into the most fields.</summary>
        private static char FindSeparator(string text)
        {
            var hint = Regex.Match(text, @"^sep=(.)\r?\n"); // a first line that Excel understands
            if (hint.Success) return hint.Groups[1].Value[0];

            int TypicalFields(char candidate)
            {
                var counts = Parse(text, candidate, 50).Where(r => r.Fields.Any(f => f.Trim().Length > 0))
                    .Select(r => r.Fields.Count).OrderBy(n => n).ToList();
                return counts.Count == 0 ? 0 : counts[counts.Count / 2];
            }
            return new[] { ';', '\t', ',', '|' }.OrderByDescending(TypicalFields).First(); // the first one when equal
        }

        /// <summary>The one the file already uses. Otherwise a semicolon means that the comma was needed for decimals.</summary>
        private string FindDecimalSign()
        {
            var signs = records.SelectMany(r => r.Fields).Select(f => Regex.Match(Unquote(f), @"^-?\d{1,3}([.,])\d{1,2}$"))
                .Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
            int commas = signs.Count(s => s == ","), points = signs.Count - commas;
            string sign = commas != points ? (commas > points ? "," : ".")
                : separator == ';' ? ","
                : separator == '\t' ? CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator
                : ".";
            return sign == separator.ToString() ? "." : sign;
        }

        private static List<Record> Parse(string text, char separator, int limit = int.MaxValue)
        {
            var records = new List<Record>();
            for (int i = 0; i < text.Length && records.Count < limit;)
            {
                var record = new Record();
                for (bool more = true; more;)
                {
                    int start = i;
                    if (i < text.Length && text[i] == '"')
                        for (i++; i < text.Length; i++)
                        {
                            if (text[i] != '"') continue;
                            if (i + 1 < text.Length && text[i + 1] == '"') i++;
                            else break;
                        }
                    while (i < text.Length && text[i] != separator && text[i] != '\r' && text[i] != '\n') i++;
                    record.Fields.Add(text.Substring(start, i - start));
                    more = i < text.Length && text[i] == separator;
                    if (more) i++;
                }
                if (i < text.Length)
                {
                    record.LineEnd = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : text[i].ToString();
                    i += record.LineEnd.Length;
                }
                records.Add(record);
            }
            return records;
        }

        private static string Unquote(string field)
            => field.Length > 1 && field[0] == '"' && field[field.Length - 1] == '"'
                ? field.Substring(1, field.Length - 2).Replace("\"\"", "\"")
                : field;

        private string Quote(string text)
            => text.IndexOfAny(new[] { separator, '"', '\r', '\n' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
