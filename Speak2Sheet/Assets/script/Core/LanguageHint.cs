using System.Linq;

namespace Speak2Sheet
{
    /// <summary>
    /// Notices that somebody probably speaks another language than the one that is set. Speech recognition mostly
    /// writes in the letters of the language it hears, whatever the setting. A foreign name has such letters too,
    /// so only speech that was not understood counts, and only when it happens repeatedly.
    /// </summary>
    public sealed class LanguageHint
    {
        public enum Advice { None, Show, Hide }

        private const int Misses = 2;
        private const int EnoughWords = 3;
        private int misses;
        private bool wasShown;

        /// <summary>For another file or language. The hint is shown once for each, because ignoring it is an answer.</summary>
        public void Reset()
        {
            misses = 0;
            wasShown = false;
        }

        /// <param name="language">The language that is set, "el" or "en".</param>
        /// <param name="understood">Whether the transcript made sense for grading.</param>
        public Advice Hear(string transcript, string language, bool understood)
        {
            string text = TextNormalizer.RemoveAnnotations(transcript);
            var words = text.Split(' ').Select(word => word.Count(TextNormalizer.IsGreek) - word.Count(TextNormalizer.IsLatin)).ToList();
            int greek = words.Count(more => more > 0), latin = words.Count(more => more < 0);
            if (greek + latin == 0) return Advice.None; // "7.5" can be any language

            // Greek speech often keeps some English words when English is set. With Greek set, single Greek words are
            // sometimes written in Latin letters ("Epta"), so those only count as English if there are several or a known one.
            bool mayBeOther = language == "el" ? latin > greek : text.Any(TextNormalizer.IsGreek);
            bool isOther = mayBeOther && (language != "el" || latin >= EnoughWords || text.Split(' ').Any(SpokenNumbers.IsEnglish));
            if (understood)
            {
                if (mayBeOther) return Advice.None;
                misses = 0;
                return Advice.Hide;
            }

            if (!isOther || wasShown || ++misses < Misses) return Advice.None;
            wasShown = true;
            return Advice.Show;
        }
    }
}
