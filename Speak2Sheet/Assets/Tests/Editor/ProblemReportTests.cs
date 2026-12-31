using System;
using System.Linq;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class ProblemReportTests
    {
        private const string Body = "Τι συνέβη;\n\n100% & more #1 + ?\nWindows 11";

        private static string Part(string address, string name)
            => Uri.UnescapeDataString(address.Substring(address.IndexOf('?') + 1).Split('&')
                .Single(part => part.StartsWith(name + "=")).Substring(name.Length + 1));

        [Test]
        public void GitHubGetsTheWholeText()
        {
            string address = ProblemReport.OnGitHub(Body);
            StringAssert.StartsWith("https://github.com/retr0sity/speak2sheet/issues/new?", address);
            Assert.AreEqual(Body, Part(address, "body"));
            Assert.IsTrue(address.All(c => c < 128 && c > 32), address);
        }

        [Test]
        public void EmailGetsSubjectAndTextWithMailLineBreaks()
        {
            string address = ProblemReport.ByEmail("Speak2Sheet 1.4.0: πρόβλημα & more", Body);
            StringAssert.StartsWith("mailto:", address);
            Assert.AreEqual("Speak2Sheet 1.4.0: πρόβλημα & more", Part(address, "subject"));
            Assert.AreEqual(Body.Replace("\n", "\r\n"), Part(address, "body"));
            Assert.AreEqual(address, ProblemReport.ByEmail("Speak2Sheet 1.4.0: πρόβλημα & more", Body.Replace("\n", "\r\n")));
        }
    }
}
