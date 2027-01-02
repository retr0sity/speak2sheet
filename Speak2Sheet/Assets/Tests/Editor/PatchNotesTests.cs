using System.Linq;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class PatchNotesTests
    {
        private const string Text = "# 1.7.0\r\n**New**\r\n- One\r\n- Two - with a dash\r\n\r\n**Fixed**\r\n- Three\r\n\r\n# 1.6.1\n**Fixed**\n- Four\n\n# 1.6.0\n**New**\n- Five\n";

        [Test]
        public void ReadsVersionsSectionsAndItems()
        {
            var all = PatchNotes.Read(Text);
            CollectionAssert.AreEqual(new[] { "1.7.0", "1.6.1", "1.6.0" }, all.Select(notes => notes.Version));
            CollectionAssert.AreEqual(new[] { "New", "Fixed" }, all[0].Sections.Select(section => section.Title));
            CollectionAssert.AreEqual(new[] { "One", "Two - with a dash" }, all[0].Sections[0].Items);
        }

        [TestCase("1.6.0", "1.7.0", "1.7.0 1.6.1")]
        [TestCase("1.6.0", "1.6.1", "1.6.1")]
        [TestCase("1.5.9", "1.6.0", "1.6.0")]
        [TestCase("1.7.0", "1.7.0", "")]
        [TestCase("1.8.0", "1.7.0", "")]
        public void ShowsWhatIsNewSinceTheLastVersionUsed(string before, string installed, string expected)
            => Assert.AreEqual(expected, string.Join(" ", PatchNotes.Since(PatchNotes.Read(Text), before, installed).Select(notes => notes.Version)));

        [TestCase("1.6.0", "1.7.0", true)]
        [TestCase("1.6.9", "2.0.0", true)]
        [TestCase("1.6.0", "1.6.1", false)]
        [TestCase("1.10.0", "1.9.0", false)]
        [TestCase("1.6.0", "1.6.0", false)]
        [TestCase("", "1.6.0", false)]
        public void TellsABigStepFromASmallOne(string before, string installed, bool isBig)
            => Assert.AreEqual(isBig, PatchNotes.IsBigStep(before, installed));
    }
}
