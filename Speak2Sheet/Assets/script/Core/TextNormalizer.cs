using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    public static class TextNormalizer
    {
        /// <summary>Uppercases and strips accents, so "Παπαδόπουλος" equals "ΠΑΠΑΔΟΠΟΥΛΟΣ".</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            var sb = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);

            // Final sigma is mapped explicitly rather than relying on the runtime's casing tables.
            return sb.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant().Replace('ς', 'Σ');
        }

        /// <summary>Removes Whisper's non-speech annotations, such as "[BLANK_AUDIO]" or "(μουσική)".</summary>
        /// <remarks>Round brackets with digits are kept: Whisper sometimes writes a spoken grade as "(7.5)".</remarks>
        public static string RemoveAnnotations(string transcript)
            => Regex.Replace(transcript ?? "", @"\[[^\]]*\]|\([^)0-9]*\)|\*[^*]*\*", " ").Trim();

        // The same sound in both alphabets, by position
        private const string Greek = "ΑΒΔΕΖΙΗΚΛΜΝΟΠΡΣΤΥΦΧΩΓΞ", Latin = "AVDEZIIKLMNOPRSTYFHOGX";

        /// <summary>
        /// Speech recognition sometimes begins a word in the wrong alphabet: "Νine" with a Greek Ν, or "Tρία" with a
        /// Latin T. Gives such words the alphabet of most of their letters.
        /// </summary>
        public static string UseOneAlphabet(string transcript)
            => Regex.Replace(transcript ?? "", @"\p{L}+", word =>
            {
                int greek = word.Value.Count(IsGreek), latin = word.Value.Count(IsLatin);
                if (greek == 0 || latin == 0) return word.Value;
                bool toGreek = greek >= latin;
                return string.Concat(word.Value.Select(c =>
                {
                    if (toGreek ? !IsLatin(c) : !IsGreek(c)) return c;
                    int sound = (toGreek ? Latin : Greek).IndexOf(Normalize(c.ToString()), System.StringComparison.Ordinal);
                    if (sound < 0) return c;
                    char other = (toGreek ? Greek : Latin)[sound];
                    return char.IsLower(c) ? char.ToLowerInvariant(other) : other;
                }));
            });

        public static bool IsGreek(char c) => char.IsLetter(c) && (c >= '\u0370' && c <= '\u03FF' || c >= '\u1F00' && c <= '\u1FFF');
        public static bool IsLatin(char c) => char.IsLetter(c) && c < '\u0250';
    }
}
