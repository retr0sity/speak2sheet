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

            // Greek speech often keeps some English words when English is set, but not the other way round
            bool isOther = language == "el" ? latin > greek : text.Any(TextNormalizer.IsGreek);
            if (understood)
            {
                if (isOther) return Advice.None;
                misses = 0;
                return Advice.Hide;
            }

            if (!isOther || wasShown || ++misses < Misses) return Advice.None;
            wasShown = true;
            return Advice.Show;
        }
    }
}
