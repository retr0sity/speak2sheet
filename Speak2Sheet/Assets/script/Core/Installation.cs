using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace Speak2Sheet
{
    /// <summary>The new version needs a large file that is not here, so it has to be downloaded in full.</summary>
    public sealed class FullDownloadNeededException : Exception
    {
        public FullDownloadNeededException(string file) : base("The update needs " + file) { }
    }

    /// <summary>
    /// The folder the app runs from, and how a new version gets into it. A package holds the whole app except
    /// the speech model, which is large and rarely changes. Windows does not let a running program be replaced,
    /// so the new version is unpacked beside it and does the replacing after the old one has closed.
    /// </summary>
    public sealed class Installation
    {
        /// <summary>In a package: one line "size path" for every file it leaves out but needs.</summary>
        public const string NeededFiles = "needed.txt";

        private const string Models = "Speak2Sheet_Data/StreamingAssets/models";
        private readonly string folder;
        private readonly int waitForLocks;

        /// <param name="waitForLocks">Milliseconds to wait between attempts when another program, such as a virus scanner, holds a file.</param>
        public Installation(string folder, int waitForLocks = 300)
        {
            this.folder = Path.GetFullPath(folder);
            this.waitForLocks = waitForLocks;
        }

        private string Work => Path.Combine(folder, "Speak2Sheet_Update");
        private string Ready => Path.Combine(Work, "ready");
        private string Old => Path.Combine(Work, "old");
        public string Package => Path.Combine(Work, "package.zip");

        /// <summary>Where the new version is unpacked, and started from to replace this one.</summary>
        public string NewVersion => Path.Combine(Work, "new");

        /// <summary>Makes room for an update. False when the app may not write to its own folder.</summary>
        public bool TryPrepare()
        {
            try
            {
                CleanUp();
                Directory.CreateDirectory(Work);
                File.WriteAllText(Path.Combine(Work, "test"), "");
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Removes what an update left behind.</summary>
        public void CleanUp()
        {
            if (Directory.Exists(Work)) Retry(() => Directory.Delete(Work, true));
        }

        /// <summary>Verifies the downloaded package and unpacks it. The installed version is not touched.</summary>
        public void Unpack(string sha256, string program)
        {
            using (var stream = File.OpenRead(Package))
            using (var algorithm = SHA256.Create())
            {
                string actual = string.Concat(algorithm.ComputeHash(stream).Select(b => b.ToString("x2")));
                if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The download is damaged.");
            }

            if (Directory.Exists(NewVersion)) Directory.Delete(NewVersion, true);
            ZipFile.ExtractToDirectory(Package, NewVersion); // refuses paths that lead out of the folder
            if (!File.Exists(Path.Combine(NewVersion, program))) throw new InvalidDataException("The package holds no app.");

            foreach (string line in File.ReadAllLines(Path.Combine(NewVersion, NeededFiles)).Where(l => l.Trim() != ""))
            {
                var parts = line.Trim().Split(new[] { ' ' }, 2);
                var file = new FileInfo(Path.Combine(folder, parts[1]));
                if (!file.Exists || file.Length != long.Parse(parts[0])) throw new FullDownloadNeededException(parts[1]);
            }
        }

        /// <summary>
        /// Puts the new version in place of the old one. Other files in the folder stay, and so do the speech models.
        /// If anything goes wrong, everything is put back.
        /// </summary>
        public void Replace()
        {
            // The slow part comes first, so that the app is incomplete only for a moment.
            Copy(NewVersion, Ready);
            File.Delete(Path.Combine(Ready, NeededFiles));
            Directory.CreateDirectory(Old);

            var moves = new List<(string from, string to)>();
            void Move(string from, string to)
            {
                Retry(() => Directory.Move(from, to)); // moves files too
                moves.Add((from, to));
            }

            try
            {
                foreach (string item in Directory.GetFileSystemEntries(Ready).Select(Path.GetFileName))
                {
                    string place = Path.Combine(folder, item);
                    if (File.Exists(place) || Directory.Exists(place)) Move(place, Path.Combine(Old, item));
                    Move(Path.Combine(Ready, item), place);
                }

                string oldModels = Path.Combine(Old, Models), models = Path.Combine(folder, Models);
                Directory.CreateDirectory(models);
                if (Directory.Exists(oldModels))
                    foreach (string model in Directory.GetFiles(oldModels, "*.gguf"))
                    {
                        string place = Path.Combine(models, Path.GetFileName(model));
                        if (!File.Exists(place)) Move(model, place);
                    }
            }
            catch
            {
                foreach (var (from, to) in Enumerable.Reverse(moves)) Retry(() => Directory.Move(to, from));
                throw;
            }
        }

        private static void Copy(string from, string to)
        {
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            foreach (string inner in Directory.GetDirectories(from)) Copy(inner, Path.Combine(to, Path.GetFileName(inner)));
        }

        private void Retry(Action action)
        {
            for (int left = 10; ; left--)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception e) when (left > 0 && (e is IOException || e is UnauthorizedAccessException))
                {
                    Thread.Sleep(waitForLocks);
                }
            }
        }
    }
}
