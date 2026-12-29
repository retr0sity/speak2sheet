using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Speak2Sheet
{
    /// <summary>
    /// A file from Google Drive on this computer. Grading always happens in this copy, so it never depends on the internet.
    /// Next to it lies the version of the last time both were equal, which shows what still has to be uploaded.
    /// </summary>
    public sealed class CloudCopy
    {
        private const string InfoName = "drive.xml", UploadedName = "uploaded.bin";

        private readonly string folder;

        internal string Id, MimeType, Account;
        internal string Checksum; // of the file on Google Drive when it has the same content as the uploaded version here, else ""

        public string FilePath { get; private set; }

        private CloudCopy(string folder) => this.folder = folder;

        private string UploadedPath => Path.Combine(folder, UploadedName);
        internal byte[] Uploaded => File.ReadAllBytes(UploadedPath);

        internal static CloudCopy Create(string root, DriveFile file, string account, byte[] content)
        {
            string folder = Path.Combine(root, Guid.NewGuid().ToString("N").Substring(0, 12));
            Directory.CreateDirectory(folder);
            var copy = new CloudCopy(folder)
            {
                Id = file.Id, MimeType = file.MimeType, Account = account, Checksum = file.Checksum,
                FilePath = Path.Combine(folder, LocalName(file.Name, GoogleDrive.Endings[file.MimeType]))
            };
            File.WriteAllBytes(copy.FilePath, content);
            copy.SetUploaded(content); // last: without it the copy does not count
            return copy;
        }

        /// <summary>The name as it is on Google Drive, as far as every system allows it.</summary>
        private static string LocalName(string name, string ending)
        {
            if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - ending.Length);
            name = new string(name.Select(c => c < ' ' || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c).Take(80).ToArray()).Trim(' ', '.');
            string start = name.Split('.')[0].Trim().ToUpperInvariant();
            bool reserved = start is "" or "CON" or "PRN" or "AUX" or "NUL"
                || start.Length == 4 && (start.StartsWith("COM") || start.StartsWith("LPT")) && char.IsDigit(start[3]);
            return (reserved ? "_" : "") + name + ending;
        }

        internal static List<CloudCopy> All(string root)
            => Directory.Exists(root) ? Directory.GetDirectories(root).Select(Read).Where(copy => copy != null).ToList() : new List<CloudCopy>();

        private static CloudCopy Read(string folder)
        {
            try
            {
                var info = XElement.Load(Path.Combine(folder, InfoName));
                var copy = new CloudCopy(folder)
                {
                    Id = (string)info.Element("id"), MimeType = (string)info.Element("type"), Account = (string)info.Element("account"),
                    Checksum = (string)info.Element("checksum"), FilePath = Path.Combine(folder, (string)info.Element("name"))
                };
                return File.Exists(copy.FilePath) && File.Exists(copy.UploadedPath) ? copy : null;
            }
            catch (Exception e) when (e is IOException || e is XmlException || e is ArgumentNullException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal void SetUploaded(byte[] content)
        {
            Replace(UploadedPath, content);
            SaveInfo();
        }

        /// <summary>Takes over the version of Google Drive. Only when nothing here waits to be uploaded, and the file is not open.</summary>
        internal void SetContent(byte[] content)
        {
            // In this order: if the app is stopped in between, nothing can look like a change that was made here
            Checksum = "";
            SaveInfo();
            Replace(UploadedPath, content);
            Replace(FilePath, content);
        }

        internal void SaveInfo()
        {
            var info = new XElement("file", new XElement("id", Id), new XElement("type", MimeType), new XElement("account", Account),
                new XElement("checksum", Checksum), new XElement("name", Path.GetFileName(FilePath)));
            Replace(Path.Combine(folder, InfoName), System.Text.Encoding.UTF8.GetBytes(info.ToString()));
        }

        private static void Replace(string path, byte[] content)
        {
            string temp = path + ".new";
            File.WriteAllBytes(temp, content);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        /// <summary>Whether something was written here that Google Drive does not have yet.</summary>
        internal bool IsWaiting()
        {
            byte[] now = File.ReadAllBytes(FilePath), uploaded = Uploaded;
            return !now.SequenceEqual(uploaded) && Merge.Changes(Cells.Of(Spreadsheet.Open(uploaded)), Cells.Of(Spreadsheet.Open(now))).Count > 0;
        }

        internal void Delete() => Directory.Delete(folder, true);
    }
}
