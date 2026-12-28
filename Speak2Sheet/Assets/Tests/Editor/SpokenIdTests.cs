using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class SpokenIdTests
    {
        [TestCase("ένα τριάντα εφτά", "137")]
        [TestCase("τριάντα εφτά", "37")]
        [TestCase("εκατόν είκοσι τρία", "123")]
        [TestCase("τρία ένα δύο μηδέν μηδέν πέντε δύο", "3120052")]
        [TestCase("είκοσι τριάντα", "2030")]
        [TestCase("δέκα τρία", "13")]
        [TestCase("2.30.1", "2301")]
        [TestCase("00459", "00459")]
        [TestCase("00 459.", "00459")]
        [TestCase("Παπαδόπουλος", "")]
        [TestCase("", "")]
        public void ExtractsDigits(string transcript, string expected)
            => Assert.AreEqual(expected, SpokenNumbers.ExtractIdDigits(transcript));
    }
}
