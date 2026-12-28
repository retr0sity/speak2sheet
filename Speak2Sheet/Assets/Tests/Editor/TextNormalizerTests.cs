using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class TextNormalizerTests
    {
        [TestCase("Παπαδόπουλος", "ΠΑΠΑΔΟΠΟΥΛΟΣ")]
        [TestCase("Μαΐου", "ΜΑΙΟΥ")]
        [TestCase(null, "")]
        public void NormalizesCaseAndAccents(string text, string expected)
            => Assert.AreEqual(expected, TextNormalizer.Normalize(text));

        [TestCase("[BLANK_AUDIO]", "")]
        [TestCase("(μουσική) επτά", "επτά")]
        [TestCase("*γέλια*", "")]
        [TestCase(null, "")]
        public void RemovesNonSpeechAnnotations(string transcript, string expected)
            => Assert.AreEqual(expected, TextNormalizer.RemoveAnnotations(transcript));
    }
}
