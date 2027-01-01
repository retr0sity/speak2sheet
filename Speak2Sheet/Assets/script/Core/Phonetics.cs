using System.Linq;
using System.Text;

namespace Speak2Sheet
{
    /// <summary>
    /// Reduces a name to how it sounds, so that Greek spellings that sound alike and Latin
    /// transcriptions compare as equal: "ΔΗΜΟΥ", "Δίμου" and "Dimou" all become "DIMU".
    /// </summary>
    public static class Phonetics
    {
        // The first matching spelling wins, so longer ones come first (NTH is N+TH, not NT+H).
        private static readonly (string Spelling, string Sound)[] Rules =
        {
            ("NTH", "NT"),
            ("ΟΥ", "U"), ("ΑΙ", "E"), ("ΕΙ", "I"), ("ΟΙ", "I"), ("ΥΙ", "I"),
            ("ΜΠ", "B"), ("ΝΤ", "D"), ("ΓΚ", "G"), ("ΓΓ", "G"),
            ("OU", "U"), ("OO", "U"), ("AI", "E"), ("EI", "I"), ("OI", "I"), ("EE", "I"),
            ("MP", "B"), ("NT", "D"), ("GK", "G"), ("GG", "G"), ("NG", "G"),
            ("PH", "F"), ("TH", "T"), ("CH", "H"), ("KH", "H"), ("GH", "G"), ("DH", "D"), ("CK", "K"),
            ("CE", "SE"), ("CI", "SI"), ("CY", "SI"), ("J", "GI"),
            ("Α", "A"), ("Β", "V"), ("Γ", "G"), ("Δ", "D"), ("Ε", "E"), ("Ζ", "Z"), ("Η", "I"), ("Θ", "T"),
            ("Ι", "I"), ("Κ", "K"), ("Λ", "L"), ("Μ", "M"), ("Ν", "N"), ("Ξ", "KS"), ("Ο", "O"), ("Π", "P"),
            ("Ρ", "R"), ("Σ", "S"), ("Τ", "T"), ("Υ", "I"), ("Φ", "F"), ("Χ", "H"), ("Ψ", "PS"), ("Ω", "O"),
            ("C", "K"), ("Q", "K"), ("X", "KS"), ("Y", "I"), ("W", "V"),
        };

        private const string Voiceless = "ΘΚΞΠΣΤΦΧΨCFHKPQSTX";

        /// <param name="word">A single word, already normalized with <see cref="TextNormalizer.Normalize"/>.</param>
        public static string Sound(string word)
        {
            var sound = new StringBuilder();
            for (int i = 0; i < word.Length;)
            {
                string part;
                int length;
                if (i + 1 < word.Length && "ΑΕAE".IndexOf(word[i]) >= 0 && "ΥU".IndexOf(word[i + 1]) >= 0)
                {
                    // αυ, ευ: "af"/"ef" before a voiceless consonant or at the end, otherwise "av"/"ev"
                    bool voiceless = i + 2 >= word.Length || Voiceless.IndexOf(word[i + 2]) >= 0;
                    part = ("ΑA".IndexOf(word[i]) >= 0 ? "A" : "E") + (voiceless ? "F" : "V");
                    length = 2;
                }
                else
                {
                    var rule = Rules.FirstOrDefault(r => string.CompareOrdinal(word, i, r.Spelling, 0, r.Spelling.Length) == 0);
                    part = rule.Sound ?? word[i].ToString();
                    length = rule.Spelling?.Length ?? 1;
                }

                foreach (char c in part)
                    if (sound.Length == 0 || sound[sound.Length - 1] != c)
                        sound.Append(c);
                i += length;
            }
            return sound.ToString();
        }
    }
}
