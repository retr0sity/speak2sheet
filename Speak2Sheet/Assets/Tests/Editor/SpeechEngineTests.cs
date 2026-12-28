using System.IO;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class SpeechEngineTests
    {
        [Test]
        public void ReportsAMissingModel()
            => Assert.Throws<FileNotFoundException>(() => new SpeechEngine("win", "missing.gguf"));
    }
}
