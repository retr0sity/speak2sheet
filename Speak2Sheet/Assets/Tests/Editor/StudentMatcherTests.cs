using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class StudentMatcherTests
    {
        // Invented students.
        private static readonly string[] Names =
        {
            "ΠΑΠΑΔΑΚΗΣ ΠΕΤΡΟΣ", "ΠΑΠΑΔΟΠΟΥΛΟΣ ΓΕΩΡΓΙΟΣ", "ΠΑΠΑΔΟΠΟΥΛΟΥ ΜΑΡΙΑ", "ΝΙΚΟΛΑΟΥ ΜΑΡΙΑ", "ΔΗΜΟΥ ΕΛΕΝΗ", ""
        };
        private static readonly string[] Ids = { "00101", "00102", "01013", "00977", "02468", "" };

        [TestCase("Παπαδόπουλος", new[] { 1, 2 }, Description = "exact match first, near miss second")]
        [TestCase("Παπαδόπουλος Γεώργιος", new[] { 1 })]
        [TestCase("Γεώργιος Παπαδόπουλος.", new[] { 1 })]
        [TestCase("Μαρία", new[] { 2, 3 })]
        [TestCase("Μαρία Νικολάου", new[] { 3 })]
        [TestCase("ο Δήμου", new[] { 4 })]
        [TestCase("Παπα δόπουλος", new[] { 1, 2 })]
        [TestCase("Νικολάο", new[] { 3 })]
        [TestCase("George Papadopoulos", new[] { 1 })]
        [TestCase("dimu.", new[] { 4 })]
        [TestCase("Maria Nicolou", new[] { 3 })]
        [TestCase("Νικολάου", new[] { 3 })]
        [TestCase("Νηκολάου", new[] { 3 })]
        [TestCase("Κωνσταντινίδης", new int[0])]
        [TestCase("", new int[0])]
        [TestCase(" . ", new int[0])]
        public void FindsByName(string query, int[] expected)
            => CollectionAssert.AreEqual(expected, StudentMatcher.FindByName(Names, query));

        [TestCase("00977", new[] { 3 })]
        [TestCase("977", new[] { 3 })]
        [TestCase("101", new[] { 0, 2 }, Description = "ending with the digits beats containing them")]
        [TestCase("02469", new[] { 4 }, Description = "one digit misheard")]
        [TestCase("13579", new int[0], Description = "nothing close: used to list everyone")]
        [TestCase("", new int[0])]
        public void FindsById(string query, int[] expected)
            => CollectionAssert.AreEqual(expected, StudentMatcher.FindById(Ids, query));
    }
}
