using System.Globalization;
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
    }
}
