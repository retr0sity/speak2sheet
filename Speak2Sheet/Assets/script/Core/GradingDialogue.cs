using System.Collections.Generic;
using System.Linq;

namespace Speak2Sheet
{
    public enum ReplyKind
    {
        /// <summary>Nothing to react to.</summary>
        None,
        /// <summary>A grade was expected but not understood.</summary>
        NoGrade,
        /// <summary>No student fits.</summary>
        NotFound,
        /// <summary>Several students fit, or one only roughly; the user has to pick.</summary>
        Choose,
        /// <summary>A student was picked and the grade is next.</summary>
        Selected,
        /// <summary>A grade for a student.</summary>
        Graded,
        Undo,
        Cancelled,
        Save,
        Stop
    }

    public sealed class Reply
    {
        public ReplyKind Kind;
        public int Student = -1;
        public decimal Grade;
        public List<int> Candidates = new List<int>();
        public string Heard = "";
        /// <summary>The grade was spelled unusually, so it may be another one than was said.</summary>
        public bool IsGuess;
    }

    /// <summary>
    /// Follows the conversation while grading: decides what a transcript means at this point.
    /// Students are indices into the lists of names and IDs.
    /// </summary>
    public sealed class GradingDialogue
    {
        private static readonly Dictionary<string, ReplyKind> Commands = new Dictionary<string, ReplyKind>
        {
            { "ΑΝΑΙΡΕΣΗ", ReplyKind.Undo }, { "UNDO", ReplyKind.Undo },
            { "ΑΚΥΡΟ", ReplyKind.Cancelled }, { "ΑΚΥΡΩΣΗ", ReplyKind.Cancelled }, { "CANCEL", ReplyKind.Cancelled },
            { "ΑΠΟΘΗΚΕΥΣΗ", ReplyKind.Save }, { "SAVE", ReplyKind.Save },
            { "ΣΤΟΠ", ReplyKind.Stop }, { "ΣΤΑΜΑΤΑ", ReplyKind.Stop }, { "ΤΕΛΟΣ", ReplyKind.Stop }, { "STOP", ReplyKind.Stop }
        };

        private static readonly HashSet<string> Next = new HashSet<string> { "ΕΠΟΜΕΝΟΣ", "ΕΠΟΜΕΝΗ", "ΕΠΟΜΕΝΟ", "NEXT" };
        private static readonly HashSet<string> Yes = new HashSet<string> { "ΝΑΙ", "ΣΩΣΤΑ", "YES", "YEAH", "CORRECT" };
        private static readonly HashSet<string> No = new HashSet<string> { "ΟΧΙ", "NO" };

        // Speech recognition spells words by ear: "Ανέρεση" is "Αναίρεση"
        private static readonly Dictionary<string, ReplyKind> CommandSounds =
            Commands.GroupBy(c => Phonetics.Sound(c.Key)).ToDictionary(same => same.Key, same => same.First().Value);

        // The place in the list, as said when picking one: ο πρώτος, η δεύτερη, the third
        private static readonly string[][] Places =
        {
            new[] { "ΠΡΩΤ", "FIRST" }, new[] { "ΔΕΥΤΕΡ", "SECOND" }, new[] { "ΤΡΙΤ", "THIRD" },
            new[] { "ΤΕΤΑΡΤ", "FOURTH" }, new[] { "ΠΕΜΠΤ", "FIFTH" }
        };

        private List<int> candidates = new List<int>();
        private decimal? waitingGrade;   // said together with a name that still has to be picked
        private string guessedFrom = ""; // what was heard if the grade is a guess
        private int lastGraded = -1;
        private bool canRegrade;

        /// <summary>The student whose grade is expected, or -1.</summary>
        public int Student { get; private set; } = -1;

        public bool IsChoosing => candidates.Count > 0;

        /// <summary>Starts again with the next student.</summary>
        public void StartOver()
        {
            Student = -1;
            candidates = new List<int>();
            waitingGrade = null;
            guessedFrom = "";
        }

        /// <summary>The latest change is no longer the spoken grade, so taking it back says nothing about that student.</summary>
        public void ChangedByHand() => canRegrade = false;

        /// <summary>For another file: also forgets who was graded last.</summary>
        public void Reset()
        {
            StartOver();
            lastGraded = -1;
            canRegrade = false;
        }

        /// <summary>The user picked a student, by voice or with the mouse.</summary>
        public Reply Pick(int student)
        {
            var grade = waitingGrade;
            string guess = guessedFrom;
            StartOver();
            if (grade.HasValue) return Write(student, grade.Value, guess);
            Student = student;
            return new Reply { Kind = ReplyKind.Selected, Student = student };
        }

        public Reply Hear(string transcript, IReadOnlyList<string> names, IReadOnlyList<string> ids)
        {
            string text = TextNormalizer.UseOneAlphabet(TextNormalizer.RemoveAnnotations(transcript)).Trim(' ', '.', ',', '!', '?', ';', '·', '"', '«', '»');
            if (!text.Any(char.IsLetterOrDigit)) return new Reply();
            string heard = text;
            text = SpokenNumbers.SpellBySound(text, written => IsName(written, names), out bool guessed);
            string guess = guessed ? heard : "";

            string word = TextNormalizer.Normalize(text);
            if (IsCommand(word, names, out var command)) return Obey(command);
            if (AsksToStop(word, names)) return Obey(ReplyKind.Stop);
            if (AsksToUndo(word, names)) return Obey(ReplyKind.Undo);
            if (IsChoosing)
            {
                int picked = PickedPlace(word);
                if (picked >= 0) return Pick(candidates[picked]);
                if (SoundsLike(No, word)) return Obey(ReplyKind.Cancelled);
            }

            string who = text;
            decimal? grade = null;
            if (SpokenNumbers.TryParseOnlyGrade(text, out decimal alone))
            {
                if (Student >= 0) return Write(Student, alone, guess);
            }
            else if (SpokenNumbers.TrySplitGrade(text, out string before, out decimal after))
            {
                who = before;
                grade = after;
            }

            if (SoundsLike(Next, TextNormalizer.Normalize(who).Trim(' ', '.', ',')))
            {
                int next = NextStudent(names);
                if (next < 0) return new Reply { Kind = ReplyKind.NotFound, Heard = heard };
                StartOver();
                waitingGrade = grade;
                guessedFrom = guess;
                return Pick(next);
            }

            var found = Find(who, grade.HasValue, text, names, ids);
            if (Student >= 0 && (found.Close.Count == 0 || found.Close.Contains(Student)))
            {
                // Not about somebody else, so it was meant as the grade: "βάλε του επτά"
                bool named = grade.HasValue && found.Close.Contains(Student); // "Καραγιάννη ένα"
                return named || SpokenNumbers.TryParseGradeInSentence(text, out alone)
                    ? Write(Student, named ? grade.Value : alone, guess)
                    : new Reply { Kind = ReplyKind.NoGrade, Heard = heard };
            }

            if (found.All.Count == 0) return new Reply { Kind = ReplyKind.NotFound, Heard = heard };

            if (IsChoosing && grade == null && found.All.All(candidates.Contains)) (grade, guess) = (waitingGrade, guessedFrom); // still about the same students
            StartOver();
            waitingGrade = grade;
            guessedFrom = guess;
            if (found.Clear.HasValue) return Pick(found.Clear.Value);
            candidates = found.All;
            return new Reply { Kind = ReplyKind.Choose, Candidates = found.All, Heard = heard };
        }

        /// <summary>A student called Τέλλος can still be graded, although that sounds like "τέλος".</summary>
        private static bool IsCommand(string word, IReadOnlyList<string> names, out ReplyKind command)
            => Commands.TryGetValue(word, out command)
                || CommandSounds.TryGetValue(Phonetics.Sound(word), out command)
                    && !IsName(word, names);

        /// <param name="word">Normalized, see <see cref="TextNormalizer"/>.</param>
        public static bool IsName(string word, IReadOnlyList<string> names)
            => names.Any(name => TextNormalizer.Normalize(name).Split(' ').Contains(word));

        /// <summary>
        /// "Στοπ στοπ", "stop please", or somebody who interrupts himself: "Καραγιάννη, στοπ". Whatever else was said is
        /// then not carried out. Not "τέλος", which also ends ordinary sentences.
        /// </summary>
        private static bool AsksToStop(string text, IReadOnlyList<string> names)
        {
            var words = text.Split(new[] { ' ', ',', '.', '!' }, System.StringSplitOptions.RemoveEmptyEntries);
            bool IsStop(string word) => Phonetics.Sound(word) == "STOP" && !IsName(word, names);
            return words.Length > 0 && (IsStop(words.Last()) || words.Length <= 3 && IsStop(words[0]));
        }

        /// <summary>
        /// "Αναίρεση" is often misheard: "Ανεραίρε", "Αν έρεση". It removes a grade, so the beginning has to be right,
        /// little else may be wrong, and a student with a similar name comes first.
        /// </summary>
        private static bool AsksToUndo(string text, IReadOnlyList<string> names)
        {
            var words = text.Split(new[] { ' ', ',', '.' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || words.Length > 2) return false;
            return (IsNearlyUndo(string.Concat(words)) || words.All(IsNearlyUndo))
                && StudentMatcher.LookUpName(names, text).Close.Count == 0;
        }

        private static bool IsNearlyUndo(string word)
        {
            string sound = Phonetics.Sound(word);
            return sound.StartsWith("ANER", System.StringComparison.Ordinal) && sound.Length >= 5 && sound.Length <= 7
                && StudentMatcher.Levenshtein(sound, "ANERESI") <= 2;
        }

        private static bool SoundsLike(HashSet<string> words, string word)
            => words.Contains(word) || words.Any(w => Phonetics.Sound(w) == Phonetics.Sound(word));

        private Reply Obey(ReplyKind command)
        {
            if (command == ReplyKind.Undo)
            {
                bool again = canRegrade;
                StartOver();
                canRegrade = false;
                if (again) Student = lastGraded; // usually the grade was wrong, not the student
                return new Reply { Kind = command, Student = Student };
            }

            if (command == ReplyKind.Cancelled) StartOver();
            return new Reply { Kind = command };
        }

        private Reply Write(int student, decimal grade, string guess)
        {
            StartOver();
            lastGraded = student;
            canRegrade = true;
            return new Reply { Kind = ReplyKind.Graded, Student = student, Grade = grade, IsGuess = guess != "", Heard = guess };
        }

        private Matches Find(string who, bool hasGrade, string text, IReadOnlyList<string> names, IReadOnlyList<string> ids)
        {
            string digits = SpokenNumbers.ExtractIdDigits(hasGrade ? who : text);
            // In a list numbered 1, 2, 3, the number in "wait one minute" would be somebody's ID
            bool isId = digits.Length >= StudentMatcher.ShortestClearId || digits.Length > 0 && SpokenNumbers.EndsWithNumber(text);
            if (isId) return Narrow(StudentMatcher.LookUpId(ids, digits));

            var byName = Narrow(StudentMatcher.LookUpName(names, who));
            if (byName.All.Count > 0 || !hasGrade) return byName;

            // "ΑΜ 7": what looked like a grade is part of an ID
            return Student >= 0 ? byName : Narrow(StudentMatcher.LookUpId(ids, SpokenNumbers.ExtractIdDigits(text)));
        }

        /// <summary>While a list is shown, a first name or part of an ID means somebody in it, if possible.</summary>
        private Matches Narrow(Matches found) => IsChoosing ? found.Among(candidates) : found;

        private int PickedPlace(string word)
        {
            if (SoundsLike(Yes, word)) return candidates.Count == 1 ? 0 : -1;

            string last = word.Split(' ').Last(); // "το δύο", "number two", "ο πρώτος"
            for (int i = 0; i < Places.Length && i < candidates.Count; i++)
                if (Places[i].Any(place => last.StartsWith(place, System.StringComparison.Ordinal) || IsPlace(last, place))) return i;

            string digits = SpokenNumbers.ExtractIdDigits(word);
            return digits.Length <= 2 && int.TryParse(digits, out int number) && number >= 1 && number <= candidates.Count
                ? number - 1 : -1;
        }

        /// <summary>"Protos" is "πρώτος": the same sounds and an ending.</summary>
        private static bool IsPlace(string word, string place)
        {
            string sound = Phonetics.Sound(word), start = Phonetics.Sound(place);
            return sound.StartsWith(start, System.StringComparison.Ordinal) && sound.Length <= start.Length + 2;
        }

        private int NextStudent(IReadOnlyList<string> names)
        {
            for (int i = (Student >= 0 ? Student : lastGraded) + 1; i < names.Count; i++)
                if (!string.IsNullOrWhiteSpace(names[i])) return i;
            return -1;
        }
    }
}
