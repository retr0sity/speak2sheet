using System.Linq;
using System.Text;

namespace Speak2Sheet
{
    /// <summary>A small gradebook of invented students for the tour. It exists only in memory and is never saved.</summary>
    public static class Practice
    {
        /// <summary>The student whom the tour asks for, as an index into the list.</summary>
        public const int Student = 2;

        private static readonly string[] Greek = { "ΑΜ", "Ονοματεπώνυμο", "Βαθμός", "Αθανασίου Νίκος", "Βλάχου Ειρήνη", "Παπαδοπούλου Μαρία", "Σταύρου Γιώργος", "Χατζή Άννα" };
        private static readonly string[] English = { "ID", "Name", "Grade", "Adams Nick", "Brown Irene", "Parker Maria", "Smith George", "Young Anna" };
        private const int Headers = 3, FirstId = 3121170;

        /// <summary>What to say: a name, a grade, and the command that takes it back.</summary>
        public static string[] Words(string language)
            => language == "el" ? new[] { "Παπαδοπούλου", "επτάμισι", "Αναίρεση" } : new[] { "Parker", "seven and a half", "Undo" };

        public static Gradebook Open(string language)
        {
            var words = language == "el" ? Greek : English;
            var rows = words.Skip(Headers).Select((name, i) => $"{FirstId + i},{name},");
            return Gradebook.InMemory(Encoding.UTF8.GetBytes(string.Join(",", words.Take(Headers)) + "\n" + string.Join("\n", rows) + "\n"));
        }
    }
}
