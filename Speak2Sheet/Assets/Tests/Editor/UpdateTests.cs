using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class UpdateTests
    {
        private const string App = "Speak2Sheet.exe", Data = "Speak2Sheet_Data/", Model = Data + "StreamingAssets/models/model.gguf";
        private string root, folder;
        private Installation installation;

        [SetUp]
        public void Install()
        {
            root = Path.Combine(Path.GetTempPath(), "speak2sheet ενημέρωση " + Guid.NewGuid().ToString("N"));
            folder = Path.Combine(root, "app");
            Write(folder, App, "old");
            Write(folder, Data + "Managed/Removed.dll", "old");
            Write(folder, Data + "Managed/Changed.dll", "old");
            Write(folder, Model, "model");
            Write(folder, Data + "StreamingAssets/models/own.gguf", "my own model");
            Write(folder, "Βαθμοί.xlsx", "my grades");
            installation = new Installation(folder, 1);
        }

        [TearDown]
        public void Delete() => Directory.Delete(root, true);

        private static void Write(string folder, string file, string text)
        {
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private string Read(string file) => File.ReadAllText(Path.Combine(folder, file));

        /// <returns>The hash of the package.</returns>
        private string Download(string needed = "5 " + Model)
        {
            string source = Path.Combine(root, "package");
            Write(source, App, "new");
            Write(source, Data + "Managed/Changed.dll", "new");
            Write(source, Data + "Managed/Added.dll", "new");
            Write(source, Installation.NeededFiles, needed + "\r\n");
            Assert.IsTrue(installation.TryPrepare());
            ZipFile.CreateFromDirectory(source, installation.Package);
            using (var algorithm = SHA256.Create())
                return string.Concat(algorithm.ComputeHash(File.ReadAllBytes(installation.Package)).Select(b => b.ToString("X2")));
        }

        private string[] Files() => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => f.Substring(folder.Length + 1).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToArray();

        [Test]
        public void ReplacesTheAppAndKeepsWhatIsNotPartOfIt()
        {
            installation.Unpack(Download(), App);
            Assert.AreEqual("old", Read(App), "nothing changes before the restart");
            installation.Replace();
            installation.CleanUp();

            Assert.AreEqual("new", Read(App));
            Assert.AreEqual("new", Read(Data + "Managed/Changed.dll"));
            Assert.AreEqual("model", Read(Model));
            Assert.AreEqual("my own model", Read(Data + "StreamingAssets/models/own.gguf"));
            Assert.AreEqual("my grades", Read("Βαθμοί.xlsx"));
            CollectionAssert.AreEqual(new[]
            {
                App, Data + "Managed/Added.dll", Data + "Managed/Changed.dll", Model, Data + "StreamingAssets/models/own.gguf", "Βαθμοί.xlsx"
            }, Files());
        }

        [Test, Platform("Win", Reason = "Linux lets a file be moved while it is open")]
        public void PutsEverythingBackWhenAFileIsInUse()
        {
            installation.Unpack(Download(), App);
            var before = Files().Where(f => !f.StartsWith("Speak2Sheet_Update")).ToArray();
            using (new FileStream(Path.Combine(folder, Data, "Managed/Changed.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Catch<Exception>(() => installation.Replace());
            installation.CleanUp();

            Assert.AreEqual("old", Read(App));
            Assert.AreEqual("old", Read(Data + "Managed/Changed.dll"));
            CollectionAssert.AreEqual(before, Files());
        }

        [Test]
        public void RefusesADamagedDownload()
        {
            string hash = Download();
            using (var stream = File.OpenWrite(installation.Package)) stream.WriteByte(0);
            Assert.Throws<InvalidDataException>(() => installation.Unpack(hash, App));
            Assert.IsFalse(Directory.Exists(installation.NewVersion));
        }

        [TestCase("6 " + Model)]
        [TestCase("5 " + Data + "StreamingAssets/models/another.gguf")]
        public void NoticesThatAnotherModelIsNeeded(string needed)
        {
            string hash = Download(needed);
            Assert.Throws<FullDownloadNeededException>(() => installation.Unpack(hash, App));
        }

        [TestCase("v1.2.3", "1.2.3")]
        [TestCase("1.10.0", "1.10.0")]
        [TestCase("v2.0.0-beta", null)]
        [TestCase("latest", null)]
        [TestCase(null, null)]
        public void ReadsTheVersionOfARelease(string tag, string version)
        {
            Assert.AreEqual(version != null, Release.TryReadTag(tag, out string read));
            Assert.AreEqual(version, read);
        }

        [TestCase("1.2.4", "1.2.3", true)]
        [TestCase("1.10.0", "1.9.9", true)]
        [TestCase("1.2.3", "1.2.3", false)]
        [TestCase("1.2.3", "1.3.0", false)]
        [TestCase("1.2.4", "unknown", false)]
        public void OffersOnlyNewerVersions(string version, string installed, bool newer)
            => Assert.AreEqual(newer, Release.IsNewer(version, installed));

        [Test]
        public void InstallsOnlyVerifiablePackagesFromTheRightPlace()
        {
            const string place = "https://example.org/downloads/";
            string digest = "sha256:" + new string('a', 64);
            Release With(string url, string hash, long size)
            {
                var release = new Release();
                release.SetPackage(url, hash, size, place);
                return release;
            }

            Assert.IsNotNull(With(place + "a.zip", digest, 5).PackageUrl);
            Assert.IsNull(With("https://example.com/a.zip", digest, 5).PackageUrl);
            Assert.IsNull(With(place + "a.zip", null, 5).PackageUrl);
            Assert.IsNull(With(place + "a.zip", "sha256:abc", 5).PackageUrl);
            Assert.IsNull(With(place + "a.zip", digest, 0).PackageUrl);
        }
    }
}
