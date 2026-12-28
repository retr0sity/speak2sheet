using System.Linq;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class PhoneticsTests
    {
        [TestCase("ΔΗΜΟΥ", "Δίμου", "Dimou", "dimu")]
        [TestCase("ΠΑΠΑΔΟΠΟΥΛΟΣ", "Papadopoulos", "Papadopoullos")]
        [TestCase("ΚΩΝΣΤΑΝΤΙΝΙΔΗΣ", "Κονσταντινίδης", "Konstantinidis", "Constantinidis")]
        [TestCase("ΧΡΗΣΤΟΣ", "Χρίστος", "Christos")]
        [TestCase("ΞΑΝΘΗ", "Xanthi")]
        [TestCase("ΕΥΑΓΓΕΛΟΣ", "Evangelos")]
        [TestCase("ΕΛΕΥΘΕΡΙΑ", "Ελεφθερία", "Eleftheria")]
        [TestCase("ΜΠΑΛΤΑΣ", "Baltas")]
        [TestCase("ΚΑΡΑΓΙΑΝΝΗ", "Karagianni", "Karajani")]
        [TestCase("ΝΙΚΟΛΑΟΥ", "Nikolaou", "Nicolaou")]
        public void SoundsTheSame(params string[] spellings)
        {
            var sounds = spellings.Select(s => Phonetics.Sound(TextNormalizer.Normalize(s))).ToList();
            Assert.AreEqual(1, sounds.Distinct().Count(), string.Join(", ", sounds));
        }

        [TestCase("ΔΗΜΟΥ", "ΔΗΜΑ")]
        [TestCase("ΒΑΚΑΣ", "ΜΠΑΚΑΣ")]
        public void SoundsDifferent(string a, string b)
            => Assert.AreNotEqual(Phonetics.Sound(a), Phonetics.Sound(b));
    }
}
