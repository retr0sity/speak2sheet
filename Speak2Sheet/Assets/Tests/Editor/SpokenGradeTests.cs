using System.Globalization;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class SpokenGradeTests
    {
        [TestCase("επτά", "7")]
        [TestCase("Δέκα.", "10")]
        [TestCase("μηδέν", "0")]
        [TestCase("7,5", "7.5")]
        [TestCase("7.5.", "7.5")]
        [TestCase("(7.5)", "7.5")]
        [TestCase("7 , 5", "7.5")]
        [TestCase("επτά κόμμα πέντε", "7.5")]
        [TestCase("Επτά, πέντε.", "7.5")]
        [TestCase("εφτακόμμαπέντε", "7.5")]
        [TestCase("7 κόμμα 5", "7.5")]
        [TestCase("οκτώ κόμμα μηδέν πέντε", "8.05")]
        [TestCase("επτά κόμμα δύο πέντε", "7.25")]
        [TestCase("επτά κόμμα εβδομήντα πέντε", "7.75")]
        [TestCase("επτά και μισό", "7.5")]
        [TestCase("7 και μισό", "7.5")]
        [TestCase("εφτάμισι", "7.5")]
        [TestCase("οκτώμισι", "8.5")]
        [TestCase("εξίμισι", "6.5")]
        [TestCase("τεσσερισήμισι", "4.5")]
        [TestCase("τρεισήμισι", "3.5")]
        [TestCase("seven point five", "7.5")]
        [TestCase("Seven point seventy five.", "7.75")]
        [TestCase("five point zero five", "5.05")]
        [TestCase("Nine and a half.", "9.5")]
        [TestCase("9 and a half", "9.5")]
        [TestCase("eight", "8")]
        [TestCase("give it a seven", "7")]
        [TestCase("μισό", "0.5")]
        [TestCase("επτά κόμμα εικοσιπέντε", "7.25")]
        [TestCase("Επτά κόμμα εβδομηνταπέντε.", "7.75")]
        [TestCase("εφτακόμμαεικοσιπέντε", "7.25")]
        [TestCase("επτά, κόμμα, πέντε", "7.5")]
        [TestCase("seven point twentyfive", "7.25")]
        [TestCase("7, παρακαλώ", "7")]
        [TestCase("βάλε επτά, ευχαριστώ", "7")]
        public void ReadsGrade(string transcript, string expected)
        {
            Assert.IsTrue(SpokenNumbers.TryParseGrade(transcript, out decimal grade), transcript);
            Assert.AreEqual(decimal.Parse(expected, CultureInfo.InvariantCulture), grade);
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("[BLANK_AUDIO]")]
        [TestCase("ευχαριστώ")]
        [TestCase("75", Description = "out of range")]
        [TestCase("έντεκα")]
        [TestCase("δεκάμισι")]
        [TestCase("εκατόν πέντε")]
        [TestCase("επτά όχι οκτώ", Description = "two numbers: ask again instead of guessing")]
        [TestCase("επτά πέντε")]
        [TestCase("eleven")]
        [TestCase("one hundred and five")]
        [TestCase("seven or eight")]
        [TestCase("cave.")]
        [TestCase("ακόμα")]
        [TestCase("επτά κόμμα", Description = "the rest was cut off")]
        [TestCase("κόμμα πέντε")]
        [TestCase("επτά κόμμα παπάκι")]
        [TestCase("seven point")]
        [TestCase("εικοσιπέντε")]
        public void AsksAgainInsteadOfGuessing(string transcript)
            => Assert.IsFalse(SpokenNumbers.TryParseGrade(transcript, out _));
    }
}
