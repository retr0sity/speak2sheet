using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class LanguageHintTests
    {
        private LanguageHint hint;

        [SetUp]
        public void SetUp() => hint = new LanguageHint();

        private void Expect(LanguageHint.Advice advice, string transcript, string language, bool understood = false)
            => Assert.AreEqual(advice, hint.Hear(transcript, language, understood), transcript);

        // Transcripts of real speech with the wrong setting
        [TestCase("en", "The Tμήμα Namsek.", "Όταν πήγατε στο εξωτερικό")]
        [TestCase("en", "Se case περίπτωση", "If you're καινοτόμος, πρέπει")]
        [TestCase("el", "Could you please close the window?", "\u039Dine.")]
        [TestCase("el", "Hannah seven.", "One thirty-seven.")]
        public void AppearsAfterTwoMisses(string language, string first, string second)
        {
            Expect(LanguageHint.Advice.None, first, language);
            Expect(LanguageHint.Advice.Show, second, language);
            Expect(LanguageHint.Advice.None, first, language);
            Expect(LanguageHint.Advice.None, second, language);
            hint.Reset();
            Expect(LanguageHint.Advice.None, first, language);
            Expect(LanguageHint.Advice.Show, second, language);
        }

        [TestCase("el", "Μπορείς να κλείσεις το παράθυρο")]
        [TestCase("el", "Το Point Marion και το Fermont είναι")]
        [TestCase("en", "Could you please close the window?")]
        [TestCase("el", "Octomycy")] // Greek words in Latin letters
        [TestCase("el", "Anerere.")]
        [TestCase("el", "Zerva deka")]
        [TestCase("el", "7.5")]
        [TestCase("en", "")]
        [TestCase("el", "[Music]")]
        public void StaysAwayInTheRightLanguage(string language, string transcript)
        {
            for (int i = 0; i < 5; i++) Expect(LanguageHint.Advice.None, transcript, language);
        }

        [Test]
        public void UnderstoodSpeechStartsTheCountAgain()
        {
            Expect(LanguageHint.Advice.None, "I have no idea.", "el");
            Expect(LanguageHint.Advice.Hide, "Καραγιάννη", "el", true);
            Expect(LanguageHint.Advice.None, "I have no idea.", "el");
        }

        [Test]
        public void ForeignNamesAndNumbersSayNothing()
        {
            for (int i = 0; i < 5; i++) Expect(LanguageHint.Advice.None, "Smith", "el", true);
            Expect(LanguageHint.Advice.None, "I have no idea.", "el");
            Expect(LanguageHint.Advice.None, "7", "el", true);
            Expect(LanguageHint.Advice.Show, "I have no idea.", "el");
        }
    }
}
