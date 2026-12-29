using System;
using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Speak2Sheet
{
    /// <summary>The little JSON that Google's interfaces need. Objects are read as XML elements, and lists as elements named "item".</summary>
    internal static class Json
    {
        /// <param name="strict">Whether an answer that is cut off or no JSON at all counts as a lost connection.</param>
        public static XElement Parse(byte[] json, bool strict = true)
        {
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(reader);
            }
            catch (Exception e) when (e is XmlException || e is FormatException || e is InvalidOperationException)
            {
                return strict ? throw new DriveException(DriveProblem.Offline, "incomplete answer", e) : new XElement("root");
            }
        }

        /// <summary>The text at a path such as "user", "emailAddress", or null.</summary>
        public static string Text(this XElement json, params string[] path)
        {
            foreach (string name in path) json = json?.Element(name);
            return json == null || (string)json.Attribute("type") == "null" ? null : json.Value;
        }

        public static string Write(object value)
        {
            if (value is double number) return number.ToString("R", CultureInfo.InvariantCulture);
            var text = new StringBuilder("\"");
            foreach (char c in value as string ?? "")
                if (c == '"' || c == '\\') text.Append('\\').Append(c);
                else if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4"));
                else text.Append(c);
            return text.Append('"').ToString();
        }
    }
}
