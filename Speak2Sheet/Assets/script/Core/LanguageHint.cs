using System.Collections.Generic;
using System.Linq;

namespace Speak2Sheet
{
    /// <summary>
    /// Notices that somebody probably speaks another language than the one that is set, from the first sign of it.
    /// Speech recognition mostly writes in the letters of the language it hears, whatever the setting. Names of
    /// students have such letters too, so they never count, and neither do commands, which work in both languages.
    /// </summary>
    public sealed class LanguageHint
    {
        public enum Advice { None, Show, Hide }

        private const int EnoughWords = 3;
        private bool wasShown;

        /// <summary>For another file or language. The hint is shown once for each, because ignoring it is an answer.</summary>
        public void Reset() => wasShown = false;

        /// <param name="language">The language that is set, "el" or "en".</param>
        /// <param name="understood">Whether the transcript made sense for grading.</param>
        /// <param name="names">The students, who may be called Ένια, which sounds like a number.</param>
        public Advice Hear(string transcript, string language, bool understood, IReadOnlyList<string> names)
        {
            var words = TextNormalizer.Normalize(TextNormalizer.UseOneAlphabet(TextNormalizer.RemoveAnnotations(transcript)))
                .Split(' ', ',', '.', '!', '?', ';', '-', '"').Where(word => word.Any(char.IsLetter)).ToList();
            if (words.Count == 0) return Advice.None; // "7.5" can be any language

            int greek = words.Count(word => word.Any(TextNormalizer.IsGreek)), latin = words.Count - greek;
            bool englishNumber = words.Any(word => SpokenNumbers.IsEnglishNumber(word) && !GradingDialogue.IsName(word, names));
            bool greekNumber = words.Any(word => SpokenNumbers.IsGreekNumber(word) && !GradingDialogue.IsName(word, names));

            // With Greek set, single Greek words are sometimes written in Latin letters ("Octomycy"), so only several
            // of them are English. "Thank you" is also what the speech model makes of noise.
            bool isOther = language == "el"
                ? englishNumber || !understood && latin >= EnoughWords && latin > greek && !greekNumber && !words.Contains("THANK")
                : !englishNumber && (greekNumber || !understood && greek > 0);

            if (isOther && !wasShown)
            {
                wasShown = true;
                return Advice.Show;
            }
            return understood && !isOther && (language == "el" ? latin <= greek : greek == 0) ? Advice.Hide : Advice.None;
        }
    }
}
