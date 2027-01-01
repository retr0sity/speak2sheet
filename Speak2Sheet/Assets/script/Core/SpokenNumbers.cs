using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    /// <summary>Reads Greek and English number words and digits out of a speech transcript.</summary>
    public static class SpokenNumbers
    {
        private const string Spoken = "spoken"; // marks a separator that was said as a word

        private enum Kind { Number, Separator, Half, Other }

        private readonly struct Item
        {
            public readonly Kind Kind;
            public readonly string Digits;
            public Item(Kind kind, string digits = null) { Kind = kind; Digits = digits; }
        }

        // Keys are normalized (uppercase, no accents). Includes common Whisper mishearings.
        private static readonly Dictionary<string, int> Words = new Dictionary<string, int>
        {
            {"ΜΗΔΕΝ", 0},
            {"ΕΝΑ", 1},
            {"ΔΥΟ", 2}, {"ΒΙΩ", 2}, {"ΒΙΟ", 2},
            {"ΤΡΙΑ", 3}, {"ΤΡΕΙΣ", 3}, {"ΤΡΙ", 3}, {"ΤΡΙΕ", 3},
            {"ΤΕΣΣΕΡΑ", 4}, {"ΤΕΣΣΕΡΙΣ", 4}, {"ΤΕΣΣΕΡΕΙΣ", 4}, {"ΤΕΣΕΡΑ", 4},
            {"ΠΕΝΤΕ", 5},
            {"ΕΞΙ", 6}, {"ΕΚΣΙ", 6},
            {"ΕΠΤΑ", 7}, {"ΕΦΤΑ", 7}, {"ΕΥΤΑ", 7},
            {"ΟΚΤΩ", 8}, {"ΟΧΤΩ", 8},
            {"ΕΝΝΕΑ", 9}, {"ΕΝΝΙΑ", 9}, {"ΕΝΙΑ", 9},
            {"ΔΕΚΑ", 10}, {"ΕΝΤΕΚΑ", 11}, {"ΔΩΔΕΚΑ", 12}, {"ΔΟΥΔΕΚΑ", 12},
            {"ΔΕΚΑΤΡΙΑ", 13}, {"ΔΕΚΑΤΕΣΣΕΡΑ", 14}, {"ΔΕΚΑΠΕΝΤΕ", 15}, {"ΔΕΚΑΕΞΙ", 16}, {"ΔΕΚΑΞΙ", 16},
            {"ΔΕΚΑΕΠΤΑ", 17}, {"ΔΕΚΑΕΦΤΑ", 17}, {"ΔΕΚΑΟΚΤΩ", 18}, {"ΔΕΚΑΟΧΤΩ", 18},
            {"ΔΕΚΑΕΝΝΕΑ", 19}, {"ΔΕΚΑΕΝΝΙΑ", 19},
            {"ΕΙΚΟΣΙ", 20}, {"ΤΡΙΑΝΤΑ", 30}, {"ΤΡΙΑΤΑ", 30}, {"ΣΑΡΑΝΤΑ", 40}, {"ΠΕΝΗΝΤΑ", 50},
            {"ΕΞΗΝΤΑ", 60}, {"ΕΒΔΟΜΗΝΤΑ", 70}, {"ΟΓΔΟΝΤΑ", 80}, {"ΕΝΕΝΗΝΤΑ", 90},
            {"ΕΚΑΤΟ", 100}, {"ΕΚΑΤΟΝ", 100}, {"ΔΙΑΚΟΣΙΑ", 200}, {"ΤΡΙΑΚΟΣΙΑ", 300}, {"ΤΕΤΡΑΚΟΣΙΑ", 400},
            {"ΠΕΝΤΑΚΟΣΙΑ", 500}, {"ΕΞΑΚΟΣΙΑ", 600}, {"ΕΠΤΑΚΟΣΙΑ", 700}, {"ΕΦΤΑΚΟΣΙΑ", 700},
            {"ΟΚΤΑΚΟΣΙΑ", 800}, {"ΟΧΤΑΚΟΣΙΑ", 800}, {"ΕΝΝΙΑΚΟΣΙΑ", 900}, {"ΕΝΝΕΑΚΟΣΙΑ", 900},

            // English words written in Greek letters
            {"ΣΙΞ", 6}, {"ΣΕΒΕΝ", 7}, {"ΦΑΙΒ", 5}, {"ΝΑΙΝ", 9},

            {"ZERO", 0}, {"ONE", 1}, {"TWO", 2}, {"THREE", 3}, {"FOUR", 4}, {"FIVE", 5}, {"SIX", 6},
            {"SEVEN", 7}, {"EIGHT", 8}, {"NINE", 9}, {"TEN", 10}, {"ELEVEN", 11}, {"TWELVE", 12},
            {"THIRTEEN", 13}, {"FOURTEEN", 14}, {"FIFTEEN", 15}, {"SIXTEEN", 16}, {"SEVENTEEN", 17},
            {"EIGHTEEN", 18}, {"NINETEEN", 19}, {"TWENTY", 20}, {"THIRTY", 30}, {"FORTY", 40},
            {"FIFTY", 50}, {"SIXTY", 60}, {"SEVENTY", 70}, {"EIGHTY", 80}, {"NINETY", 90},
        };

        private static readonly HashSet<string> EnglishInGreek = new HashSet<string> { "ΣΙΞ", "ΣΕΒΕΝ", "ΦΑΙΒ", "ΝΑΙΝ" };

        // Left out: mishearings and short forms that sound like ordinary words, such as "try" and "trees"
        private static readonly HashSet<string> OnlyBySpelling = new HashSet<string> { "ΒΙΩ", "ΒΙΟ", "ΤΡΙ", "ΤΡΙΕ", "ΤΡΕΙΣ" };

        private static readonly Dictionary<string, string> Sounds = Words.Keys
            .Where(word => TextNormalizer.IsGreek(word[0]) && !OnlyBySpelling.Contains(word) && !EnglishInGreek.Contains(word))
            .GroupBy(Phonetics.Sound).ToDictionary(same => same.Key, same => same.First());

        private const string HalfSound = "MISI";
        private static readonly Dictionary<string, string> HalfSounds = Sounds
            .Where(number => Words[number.Value] <= 10)
            .ToDictionary(number => number.Key + HalfSound, number => number.Value + "ΜΙΣΙ");

        /// <summary>
        /// Speech recognition spells words by ear and may use the wrong letters for it: "Epta" is "επτά" and "Octomycy"
        /// is "οκτώμισι". Gives Greek number words their usual spelling and leaves everything else as it is.
        /// </summary>
        /// <param name="isName">Whether a normalized word belongs to a student, who may be called Ένια.</param>
        /// <param name="guessed">Whether a number was in the wrong alphabet or not quite right. Another Greek spelling of the same sounds is none.</param>
        public static string SpellBySound(string transcript, System.Func<string, bool> isName, out bool guessed)
        {
            guessed = false;
            var parts = Regex.Split(transcript ?? "", @"(\p{L}+)"); // the words are at the odd places
            for (int i = 1; i < parts.Length; i += 2)
            {
                string word = TextNormalizer.Normalize(parts[i]);
                if (word == "ΕΝΝΟΙΑ" || isName(word) || Expand(word).All(Words.ContainsKey)) continue;
                string sound = Phonetics.Sound(word), number = NumberThatSoundsLike(sound);
                if (number == null) continue;
                guessed |= TextNormalizer.IsLatin(word[0]) || Phonetics.Sound(number) != sound;
                parts[i] = number;
            }

            // "misi" and "komma" are only part of a grade next to a number
            bool IsNumberAt(int i) => i > 0 && i < parts.Length && IsNumber(TextNormalizer.Normalize(parts[i]));
            string SoundAt(int i) => i > 0 && i < parts.Length ? Phonetics.Sound(TextNormalizer.Normalize(parts[i])) : "";
            for (int i = 3; i < parts.Length; i += 2)
            {
                string sound = SoundAt(i);
                if (sound == "KOMA" && IsNumberAt(i - 2) && IsNumberAt(i + 2)) parts[i] = "ΚΟΜΜΑ";
                if (sound != HalfSound && sound != "MISO") continue;
                if (IsNumberAt(i - 2)) parts[i] = "ΜΙΣΟ";
                else if (SoundAt(i - 2) == "KE" && IsNumberAt(i - 4)) (parts[i - 2], parts[i]) = ("ΚΑΙ", "ΜΙΣΟ");
            }
            return string.Concat(parts);
        }

        private static string NumberThatSoundsLike(string sound)
        {
            if (Sounds.TryGetValue(sound, out string word) || HalfSounds.TryGetValue(sound, out word)) return word;
            if (sound.Length < HalfSound.Length + 3) return null;
            // Nothing else sounds nearly like "οκτώμισι", so one sound may be off there
            var close = HalfSounds.Where(half => StudentMatcher.Levenshtein(half.Key, sound) <= 1).Select(half => half.Value).ToList();
            return close.Select(half => Words[half.Substring(0, half.Length - 4)]).Distinct().Count() == 1 ? close[0] : null;
        }

        /// <summary>"Seven", also when it was written in Greek letters: "Σέβεν".</summary>
        public static bool IsEnglishNumber(string word)
        {
            string bare = Bare(word);
            return bare.Length > 2 && Words.ContainsKey(bare) && (TextNormalizer.IsLatin(bare[0]) || EnglishInGreek.Contains(bare));
        }

        /// <summary>"Επτά", also when it was written in Latin letters: "Epta".</summary>
        public static bool IsGreekNumber(string word)
        {
            string bare = Bare(word);
            if (bare.Length < 3 || bare == "ΕΝΝΟΙΑ" || EnglishInGreek.Contains(bare)) return false;
            return Words.ContainsKey(bare) ? TextNormalizer.IsGreek(bare[0]) : NumberThatSoundsLike(Phonetics.Sound(bare)) != null;
        }

        /// <summary>
        /// Joins every number in the transcript into one digit string:
        /// "ένα τριάντα εφτά" => "137", "2.30.1" => "2301". Empty if there are none.
        /// </summary>
        public static string ExtractIdDigits(string transcript)
            => string.Concat(Read(transcript).Where(i => i.Kind == Kind.Number).Select(i => i.Digits));

        /// <summary>"Student 12", but not "wait two minutes".</summary>
        public static bool EndsWithNumber(string transcript)
            => Read(transcript).Where(item => item.Kind != Kind.Separator).Select(item => item.Kind).DefaultIfEmpty(Kind.Other).Last() == Kind.Number;

        /// <summary>
        /// Reads a single grade: "επτά κόμμα πέντε", "7,5", "επτά και μισό", "εφτάμισι", "seven point five", "seven and a half".
        /// Fails when there is no number, more than one, or one that is not a valid grade,
        /// so that the user is asked again instead of a guess being written.
        /// </summary>
        public static bool TryParseGrade(string transcript, out decimal grade)
        {
            grade = 0m;
            var items = Read(transcript);
            string found = null;
            if (SaysCommaAlone(items)) return false; // the rest of the grade was not understood

            for (int i = 0; i < items.Count; i++)
            {
                string value;
                if (items[i].Kind == Kind.Number)
                {
                    value = items[i].Digits;
                    if (KindAt(items, i + 1) == Kind.Half)
                    {
                        value += ".5";
                        i++;
                    }
                    else if (KindAt(items, i + 1) == Kind.Separator && KindAt(items, i + 2) == Kind.Number)
                    {
                        value += ".";
                        i++;
                        while (KindAt(items, i + 1) == Kind.Number)
                            value += items[++i].Digits;
                    }
                }
                else if (items[i].Kind == Kind.Half) value = "0.5";
                else continue;

                if (found != null) return false;
                found = value;
            }

            return found != null && Grade.TryParse(found, out grade);
        }

        /// <summary>Like <see cref="TryParseGrade"/>, but fails when anything else was said too.</summary>
        public static bool TryParseOnlyGrade(string transcript, out decimal grade)
            => TryParseGrade(transcript, out grade) && Read(transcript).All(item => item.Kind != Kind.Other);

        // Said between a student and the grade
        private static readonly HashSet<string> Fillers = new HashSet<string>
            { "ΜΕ", "ΒΑΘΜΟΣ", "ΒΑΘΜΟ", "ΠΑΙΡΝΕΙ", "ΠΗΡΕ", "ΕΧΕΙ", "GRADE", "GETS", "GOT", "WITH", "HAS", "A" };

        // Said around a grade when talking to the app: "βάλε του επτά, παρακαλώ"
        private static readonly HashSet<string> Requests = new HashSet<string>
        {
            "ΒΑΛΕ", "ΒΑΛΤΕ", "ΔΩΣΕ", "ΓΡΑΨΕ", "ΤΟΥ", "ΤΗΣ", "ΤΟ", "ΤΟΝ", "ΤΗΝ", "ΕΝΑ", "ΕΙΝΑΙ", "ΛΟΙΠΟΝ", "ΕΝΤΑΞΕΙ",
            "GIVE", "PUT", "WRITE", "HIM", "HER", "THEM", "IT", "IS", "THE", "AN", "OK", "OKAY"
        };
        private static readonly HashSet<string> Thanks = new HashSet<string> { "ΠΑΡΑΚΑΛΩ", "ΕΥΧΑΡΙΣΤΩ", "PLEASE", "THANKS", "THANK", "YOU" };

        /// <summary>
        /// Reads the grade in a whole sentence. It has to come last, or else "wait two minutes" would be a 2. "Ένα" and
        /// "one" are ordinary words too ("this one"), and a half may be the rest of a grade that was not understood,
        /// so they only count next to words that belong to a grade.
        /// </summary>
        public static bool TryParseGradeInSentence(string transcript, out decimal grade)
        {
            if (TryParseOnlyGrade(transcript, out grade)) return true;

            var words = (transcript ?? "").Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).ToList();
            while (words.Count > 0 && Thanks.Contains(Bare(words.Last()))) words.RemoveAt(words.Count - 1);
            string sentence = string.Join(" ", words);
            if (TryParseOnlyGrade(sentence, out grade)) return true;
            if (!TrySplitGrade(sentence, out string before, out grade)) return false;
            return grade != 1 && grade != 0.5m || before.Split(' ').Select(Bare).All(word => Requests.Contains(word) || Fillers.Contains(word));
        }

        private static string Bare(string word) => TextNormalizer.Normalize(word).Trim('.', ',', ':', '!', ';');

        /// <summary>Takes a grade off the end: "Παπαδόπουλος επτά και μισό" => "Παπαδόπουλος" and 7.5. Numbers before it would be an ID, whose last digit is no grade.</summary>
        public static bool TrySplitGrade(string transcript, out string before, out decimal grade)
        {
            var words = (transcript ?? "").Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).ToList();
            for (int i = 1; i < words.Count; i++)
            {
                if (!TryParseOnlyGrade(string.Join(" ", words.Skip(i)), out grade)) continue;
                if (ExtractIdDigits(string.Join(" ", words.Take(i))) != "") break;
                if (grade == 0.5m && And.Contains(Bare(words[i - 1]))) break; // half of a grade that was not understood
                var rest = words.Take(i).ToList();
                while (rest.Count > 1 && Fillers.Contains(Bare(rest.Last()))) rest.RemoveAt(rest.Count - 1);
                before = string.Join(" ", rest);
                return true;
            }
            before = null;
            grade = 0m;
            return false;
        }

        /// <summary>Whether "κόμμα" or "point" was said without a number on both sides. A comma the recogniser wrote means nothing.</summary>
        private static bool SaysCommaAlone(List<Item> items)
            => Enumerable.Range(0, items.Count).Any(i => items[i].Kind == Kind.Separator && items[i].Digits == Spoken
                && (i == 0 || items[i - 1].Kind != Kind.Number || KindAt(items, i + 1) != Kind.Number));

        private static Kind KindAt(List<Item> items, int index)
            => index < items.Count ? items[index].Kind : Kind.Other;

        private static List<Item> Read(string transcript)
        {
            var items = new List<Item>();
            var tokens = Regex.Matches(
                    TextNormalizer.Normalize(TextNormalizer.RemoveAnnotations(transcript)), @"[0-9]+|\p{L}+|[.,]")
                .Cast<Match>().SelectMany(m => Expand(m.Value)).ToList();

            // Number words being combined, e.g. τριάντα + εφτά. "last" is -1 when none is open.
            int sum = 0, last = -1;
            void CloseNumber()
            {
                if (last >= 0) items.Add(new Item(Kind.Number, sum.ToString(CultureInfo.InvariantCulture)));
                last = -1;
            }

            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (token == "HUNDRED")
                {
                    // "two hundred", unlike Greek, says the hundreds as a separate word
                    if (last >= 1 && last < 10 && sum < 10) sum *= 100;
                    else { CloseNumber(); sum = 100; }
                    last = 100;
                    continue;
                }
                if (token == "AND" && last >= 100 && i + 1 < tokens.Count && Words.ContainsKey(tokens[i + 1])) continue;

                if (Words.TryGetValue(token, out int value))
                {
                    if (Combines(last, value) && !(last == 10 && tokens[i - 1] == "TEN")) sum += value;
                    else { CloseNumber(); sum = value; }
                    last = value;
                    continue;
                }

                CloseNumber();
                if (char.IsDigit(token[0])) items.Add(new Item(Kind.Number, token));
                else if (token == "." || token == "," || token == "POINT" || token == "ΚΟΜΜΑ")
                {
                    bool spoken = char.IsLetter(token[0]);
                    if (items.Count > 0 && items[items.Count - 1].Kind == Kind.Separator)
                    {
                        if (!spoken) continue;
                        items.RemoveAt(items.Count - 1);
                    }
                    items.Add(new Item(Kind.Separator, spoken ? Spoken : null));
                }
                else if (IsHalf(token)) items.Add(new Item(Kind.Half));
                else if (LeadsToHalf(tokens, i))
                {
                    // "and a half" of something that was not understood: like a comma alone
                    if (And.Contains(token) && (items.Count == 0 || items[items.Count - 1].Kind != Kind.Number)) items.Add(new Item(Kind.Separator, Spoken));
                }
                else items.Add(new Item(Kind.Other));
            }
            CloseNumber();
            return items;
        }

        private static bool Combines(int last, int next)
        {
            if (last >= 100) return next > 0 && next < 100;
            if (last >= 20) return next > 0 && next < 10;
            return last == 10 && next >= 3 && next < 10; // "δέκα τρία" heard as two words
        }

        private static bool IsHalf(string token) => token == "HALF" || Regex.IsMatch(token, "^ΜΙΣ[ΟΙΗΥ]$");

        private static readonly HashSet<string> And = new HashSet<string> { "ΚΑΙ", "ΚΙ", "AND" };

        /// <summary>True for the filler in "και μισό" and "and a half".</summary>
        private static bool LeadsToHalf(List<string> tokens, int i)
        {
            while (i < tokens.Count && (And.Contains(tokens[i]) || tokens[i] == "A")) i++;
            return i < tokens.Count && IsHalf(tokens[i]);
        }

        private static bool IsNumber(string token) => Words.ContainsKey(token) || TrySplitTens(token, out _, out _);

        /// <summary>ΕΙΚΟΣΙΠΕΝΤΕ => ΕΙΚΟΣΙ and ΠΕΝΤΕ, the way such numbers are often written.</summary>
        private static bool TrySplitTens(string token, out string tens, out string units)
        {
            tens = units = null;
            if (Words.ContainsKey(token)) return false;
            for (int length = 5; length < token.Length; length++)
            {
                tens = token.Substring(0, length);
                units = token.Substring(length);
                if (Words.TryGetValue(tens, out int ten) && ten >= 20 && ten < 100
                    && Words.TryGetValue(units, out int unit) && Combines(ten, unit)) return true;
            }
            return false;
        }

        /// <summary>Splits words Whisper glues together: ΕΦΤΑΚΟΜΜΑΠΕΝΤΕ and ΕΦΤΑΜΙΣΙ.</summary>
        private static IEnumerable<string> Expand(string token)
        {
            var comma = Regex.Match(token, "^(.*?)Κ[ΟΩ]ΜΜ?Α(.*)$");
            if (comma.Success)
            {
                string before = comma.Groups[1].Value, after = comma.Groups[2].Value;
                if ((before == "" || IsNumber(before)) && (after == "" || IsNumber(after)))
                    return Expand(before).Append("ΚΟΜΜΑ").Concat(Expand(after)).Where(t => t != "");
            }

            if (TrySplitTens(token, out string tens, out string units)) return new[] { tens, units };

            var half = Regex.Match(token, "^(.+)ΜΙΣ[ΙΗΥ]$");
            if (half.Success)
            {
                string stem = half.Groups[1].Value;
                if (stem == "ΜΙΑ") stem = "ΕΝΑ";
                if (!Words.ContainsKey(stem)) stem = stem.TrimEnd('Η', 'Ι'); // τεσσερισ(ή)μισι
                if (Words.ContainsKey(stem)) return new[] { stem, "ΜΙΣΟ" };
            }

            return new[] { token };
        }
    }
}
