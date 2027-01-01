using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class LanguageHintTests
    {
        private static readonly string[] Names = { "Καραγιάννη Βασιλική", "Ένια Δήμου", "Smith John", "Ena Papadaki" };
        private LanguageHint hint;

        [SetUp]
        public void SetUp() => hint = new LanguageHint();

        private void Expect(LanguageHint.Advice advice, string transcript, string language, bool understood = false)
            => Assert.AreEqual(advice, hint.Hear(transcript, language, understood, Names), transcript);

        // Transcripts of real speech with the wrong setting
        [TestCase("en", "The Tμήμα Namsek.")]
        [TestCase("en", "Όταν πήγατε στο εξωτερικό")]
        [TestCase("en", "Se case περίπτωση")]
        [TestCase("en", "If you're καινοτόμος, πρέπει")]
        [TestCase("el", "Could you please close the window?")]
        [TestCase("el", "\u039Dine.")]
        [TestCase("el", "Hannah seven.")]
        [TestCase("el", "One thirty-seven.")]
        public void AppearsAtTheFirstMiss(string language, string transcript)
        {
            Expect(LanguageHint.Advice.Show, transcript, language);
            Expect(LanguageHint.Advice.None, transcript, language);
            hint.Reset();
            Expect(LanguageHint.Advice.Show, transcript, language);
        }

        [TestCase("el", "Seven")]
        [TestCase("el", "Σέβεν.")]
        [TestCase("el", "Σιξ")]
        [TestCase("el", "φάιβ")]
        [TestCase("el", "Νάιν")]
        [TestCase("el", "Καραγιάννη seven")]
        [TestCase("el", "Seven point five")]
        [TestCase("en", "επτά")]
        [TestCase("en", "Epta.")]
        [TestCase("en", "Octomycy")]
        [TestCase("en", "Καραγιάννη οκτώμισι")]
        [TestCase("en", "Karagianni, deka")]
        public void AppearsForANumberThatWasUnderstood(string language, string transcript)
            => Expect(LanguageHint.Advice.Show, transcript, language, true);

        [TestCase("el", "Μπορείς να κλείσεις το παράθυρο")]
        [TestCase("el", "Το Point Marion και το Fermont είναι")]
        [TestCase("en", "Could you please close the window?")]
        [TestCase("el", "Octomycy")] // Greek words in Latin letters
        [TestCase("el", "Anerere.")]
        [TestCase("el", "Zerva deka")]
        [TestCase("el", "Vale tou epta")]
        [TestCase("el", "Medicare.")]
        [TestCase("el", "Thank you very much.")] // noise
        [TestCase("el", "7.5")]
        [TestCase("en", "")]
        [TestCase("el", "[Music]")]
        [TestCase("en", "Καραγιανη seven")] // an English grade for a Greek name
        public void StaysAwayInTheRightLanguage(string language, string transcript)
        {
            for (int i = 0; i < 5; i++) Expect(LanguageHint.Advice.None, transcript, language);
        }

        [TestCase("en", "Καραγιάννη")]
        [TestCase("en", "Ένια")]
        [TestCase("en", "Ena")]
        [TestCase("en", "Καραγιάννη seven")]
        [TestCase("en", "Στοπ")]
        [TestCase("el", "Smith")]
        [TestCase("el", "John Smith 7")]
        [TestCase("el", "Stop")]
        [TestCase("el", "Undo")]
        public void NamesAndCommandsSayNothing(string language, string transcript)
            => Assert.AreNotEqual(LanguageHint.Advice.Show, hint.Hear(transcript, language, true, Names));

        [Test]
        public void GoesAwayWhenTheRightLanguageIsUnderstood()
        {
            Expect(LanguageHint.Advice.Show, "I have no idea.", "el");
            Expect(LanguageHint.Advice.None, "Smith", "el", true);
            Expect(LanguageHint.Advice.None, "7", "el", true);
            Expect(LanguageHint.Advice.None, "seven", "el", true);
            Expect(LanguageHint.Advice.Hide, "Καραγιάννη", "el", true);
        }
    }
}
