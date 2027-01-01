using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class GradingDialogueTests
    {
        private static readonly string[] Names =
        {
            "Παπαδόπουλος Γιώργος", "Παπαδόπουλος Νίκος", "Καραγιάννη Βασιλική", "Δήμου Μαρία", "", "Αντωνίου Μαρία", "Κωνσταντινίδης Άρης"
        };
        private static readonly string[] Ids = { "3120052", "3120061", "3120107", "3119007", "", "3118152", "3120200" };

        private GradingDialogue dialogue;

        [SetUp]
        public void SetUp() => dialogue = new GradingDialogue();

        private Reply Say(string transcript) => dialogue.Hear(transcript, Names, Ids);

        private void Expect(string transcript, ReplyKind kind, int student = -1, double grade = 0)
        {
            var reply = Say(transcript);
            Assert.AreEqual(kind, reply.Kind, transcript);
            if (student >= 0) Assert.AreEqual(student, reply.Student, transcript);
            if (kind == ReplyKind.Graded) Assert.AreEqual((decimal)grade, reply.Grade, transcript);
        }

        [TestCase("Καραγιάννη.", 2)]
        [TestCase("Vasiliki Karajani", 2)]
        [TestCase("Κωνσταντινίδη", 6)]
        [TestCase("Γιώργος Παπαδόπουλος", 0)]
        [TestCase("3120107", 2)]
        [TestCase("τριάντα ένα δεκαοκτώ ένα πέντε δύο", 5)]
        [TestCase("εκατόν πενήντα δύο", 5)]
        public void AClearStudentNeedsNoClick(string transcript, int student)
        {
            Expect(transcript, ReplyKind.Selected, student);
            Expect("επτά και μισό", ReplyKind.Graded, student, 7.5);
            Assert.AreEqual(-1, dialogue.Student);
        }

        [TestCase("δύο", 1)]
        [TestCase("Το 2.", 1)]
        [TestCase("ο πρώτος", 0)]
        [TestCase("the second", 1)]
        [TestCase("Νίκος", 1)]
        [TestCase("052", 0)]
        public void SeveralStudentsArePickedByVoice(string answer, int student)
        {
            var reply = Say("Παπαδόπουλος");
            Assert.AreEqual(ReplyKind.Choose, reply.Kind);
            CollectionAssert.AreEqual(new[] { 0, 1 }, reply.Candidates);
            Expect(answer, ReplyKind.Selected, student);
        }

        [TestCase("Καραγιάννη επτά", 2, 7)]
        [TestCase("Βασιλική Καραγιάννη, 7,5.", 2, 7.5)]
        [TestCase("Karagianni gets seven point five", 2, 7.5)]
        [TestCase("Κωνσταντινίδης με οκτώμισι", 6, 8.5)]
        public void StudentAndGradeInOneBreath(string transcript, int student, double grade)
            => Expect(transcript, ReplyKind.Graded, student, grade);

        [Test]
        public void TheLastDigitOfAnIdIsNoGrade()
            => Assert.AreNotEqual(ReplyKind.Graded, Say("τριάντα ένα είκοσι μηδέν ένα μηδέν επτά").Kind);

        [Test]
        public void AGradeWaitsUntilTheStudentIsPicked()
        {
            Expect("Παπαδόπουλος έξι", ReplyKind.Choose);
            Expect("ένα", ReplyKind.Graded, 0, 6);
            Expect("Μαρία πέντε", ReplyKind.Choose);
            Expect("Δήμου", ReplyKind.Graded, 3, 5);
        }

        [Test]
        public void GradingInListOrder()
        {
            Expect("επόμενος", ReplyKind.Selected, 0);
            Expect("πέντε", ReplyKind.Graded, 0, 5);
            Expect("Επόμενος, 6.", ReplyKind.Graded, 1, 6);
            Expect("Next. Seven.", ReplyKind.Graded, 2, 7);
            Expect("next", ReplyKind.Selected, 3);
            Expect("επόμενη", ReplyKind.Selected, 5);
            Expect("επόμενος δέκα", ReplyKind.Graded, 6, 10);
            Expect("επόμενος", ReplyKind.NotFound);
        }

        [Test]
        public void AnotherStudentCorrectsAWrongOne()
        {
            Expect("Καραγιάννη", ReplyKind.Selected, 2);
            Expect("Κωνσταντινίδης", ReplyKind.Selected, 6);
            Expect("3120107", ReplyKind.Selected, 2);
            Expect("Δήμου επτά", ReplyKind.Graded, 3, 7);
        }

        [TestCase("Βάλε του επτά")]
        [TestCase("Καραγιάννη επτά")]
        [TestCase("Βασιλική, 7")]
        [TestCase("Βάλε επτά, παρακαλώ.")]
        [TestCase("Give her a seven please")]
        [TestCase("Εντάξει, επτά")]
        public void OtherWordsAroundAGradeDoNotMatter(string transcript)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.Graded, 2, 7);
        }

        [TestCase("ένα")]
        [TestCase("One.")]
        [TestCase("Βάλε της ένα")]
        [TestCase("give her a one")]
        [TestCase("Καραγιάννη ένα")]
        public void AOneCanStillBeGiven(string transcript)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.Graded, 2, 1);
        }

        [TestCase("τι ώρα είναι")]
        [TestCase("πέντε ή έξι")]
        [TestCase("δώδεκα")]
        [TestCase("περίμενε ένα λεπτό")]
        [TestCase("έχω δύο παιδιά εδώ")]
        [TestCase("wait one second")]
        [TestCase("not that one")]
        [TestCase("this one")]
        [TestCase("άλλο ένα")]
        public void AnUnclearGradeIsNotWritten(string transcript)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.NoGrade);
            Assert.AreEqual(2, dialogue.Student, "stays for another try");
        }

        [TestCase("Ανιά και μισό")]
        [TestCase("Dave and a half.")]
        [TestCase("και μισό")]
        [TestCase("and a half")]
        [TestCase("Ανιά μισό")]
        [TestCase("Καραγιάννη ανιά και μισό")]
        public void HalfOfAnUnknownGradeIsNotWritten(string transcript)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.NoGrade);
            Expect("εννέα και μισό", ReplyKind.Graded, 2, 9.5);
        }

        [TestCase("μισό", 0.5)]
        [TestCase("a half", 0.5)]
        [TestCase("βάλε του μισό", 0.5)]
        [TestCase("Καραγιάννη μισό", 0.5)]
        [TestCase("\u039Dine and a half.", 9.5)] // begins with a Greek Ν
        [TestCase("\u039Dine", 9)]
        [TestCase("Tρία", 3)]                      // begins with a Latin T
        [TestCase("Eπτά και μισό", 7.5)]          // begins with a Latin E
        [TestCase("Dέκα", 10)]
        public void HalvesAndMixedAlphabetsAreUnderstood(string transcript, double grade)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.Graded, 2, grade);
        }

        [TestCase("Στοπ στοπ")]
        [TestCase("Stop, stop.")]
        [TestCase("Στοπ τώρα")]
        [TestCase("Stop please")]
        [TestCase("Σταμάτα")]
        [TestCase("Καραγιάννη στοπ")]
        [TestCase("Παπαδόπουλος επτά, στοπ.")]
        [TestCase("Επτά κόμμα στοπ")]
        public void StopWorksInTheMiddleOfSomethingElse(string transcript)
        {
            Say("Δήμου");
            Expect(transcript, ReplyKind.Stop);
            Expect("επτά", ReplyKind.Graded, 3, 7);
        }

        [TestCase("Ανεραιρε")] // what a tester got
        [TestCase("Ανερέρε.")]
        [TestCase("Anerere")]
        [TestCase("Αναίρεσε")]
        [TestCase("Αν έρεση")]
        [TestCase("Αναίρεση, αναίρεση")]
        public void NearMissesOfUndoCount(string transcript)
        {
            Say("Καραγιάννη");
            Expect("επτά", ReplyKind.Graded, 2, 7);
            Expect(transcript, ReplyKind.Undo, 2);
        }

        [TestCase("Ανεργία")]
        [TestCase("Άνεργος")]
        [TestCase("Άνεση")]
        [TestCase("Ανέβηκε")]
        [TestCase("Αίρεση")]
        [TestCase("Ανέρχεται")]
        public void OtherWordsUndoNothing(string transcript)
        {
            Say("Καραγιάννη");
            Assert.AreNotEqual(ReplyKind.Undo, Say(transcript).Kind);
        }

        [Test]
        public void AStudentWithANameLikeUndoCanBeChosen()
            => Assert.AreEqual(ReplyKind.Selected, new GradingDialogue().Hear("Ανερέσης", new[] { "Ανερέσης Πέτρος", "Δήμου Μαρία" }, new[] { "1001", "1002" }).Kind);

        [TestCase("Στοπάκη")]
        [TestCase("Στο παράθυρο")]
        [TestCase("Δεν είναι αυτό το τέλος")]
        public void OtherWordsDoNotStop(string transcript)
        {
            Say("Καραγιάννη");
            Assert.AreNotEqual(ReplyKind.Stop, Say(transcript).Kind);
        }

        // The first three are what testers got
        [TestCase("Octomycy", 8.5)]
        [TestCase("Oktomysy", 8.5)]
        [TestCase("Οκτόμυσι", 8.5)]
        [TestCase("Octomisa", 8.5)]
        [TestCase("Eftamisi.", 7.5)]
        [TestCase("Οκτώ μυσί", 8.5)]
        [TestCase("Epta ke misi", 7.5)]
        [TestCase("Epta komma pente", 7.5)]
        [TestCase("Epta.", 7)]
        [TestCase("Efta", 7)]
        [TestCase("Σέβεν", 7)]
        [TestCase("Ennea.", 9)]
        [TestCase("Enya.", 9)]
        [TestCase("Octo.", 8)]
        [TestCase("Dio", 2)]
        [TestCase("Ena.", 1)]
        [TestCase("Deka", 10)]
        public void NumbersCountByTheirSound(string transcript, double grade)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.Graded, 2, grade);
        }

        [TestCase("Let me try")]
        [TestCase("Missy")]
        [TestCase("miso")]
        [TestCase("Δεν καταλαβαίνω την έννοια")]
        [TestCase("coma")]
        public void WordsThatOnlySoundSimilarAreNoGrades(string transcript)
        {
            Say("Καραγιάννη");
            Expect(transcript, ReplyKind.NoGrade);
        }

        [Test]
        public void NamesThatSoundLikeNumbersStayNames()
        {
            var people = new[] { "Παπαδοπούλου Ένοια", "Παπαδοπούλου Άννα", "Enea Rossi" };
            var numbers = new[] { "1001", "1002", "1003" };
            Assert.AreEqual(0, new GradingDialogue().Hear("Παπαδοπούλου Ένοια", people, numbers).Student);
            Assert.AreEqual(2, new GradingDialogue().Hear("Rossi Enea", people, numbers).Student);
        }

        [TestCase("Ena", 0)]
        [TestCase("To ena.", 0)]
        [TestCase("Dio", 1)]
        [TestCase("To dio", 1)]
        [TestCase("Protos", 0)]
        [TestCase("O defteros", 1)]
        public void PicksFromTheListBySound(string transcript, int student)
        {
            Expect("Παπαδόπουλος", ReplyKind.Choose);
            Expect(transcript, ReplyKind.Selected, student);
        }

        [TestCase("Vασιλική", 2)]
        [TestCase("\u0392asiliki Karajani", 2)]
        public void NamesInMixedAlphabetsAreFound(string transcript, int student) => Expect(transcript, ReplyKind.Selected, student);

        [Test]
        public void UndoAsksForTheSameStudentAgain()
        {
            Say("Καραγιάννη επτά");
            Expect("Αναίρεση.", ReplyKind.Undo, 2);
            Expect("οκτώ", ReplyKind.Graded, 2, 8);
            Say("Undo");
            Assert.AreEqual(-1, dialogue.Hear("undo", Names, Ids).Student, "the change before that belongs to somebody else");
        }

        [TestCase("Ανέρεση", ReplyKind.Undo)]
        [TestCase("Αναίρεσι.", ReplyKind.Undo)]
        [TestCase("Άκειρο", ReplyKind.Cancelled)]
        [TestCase("Αποθήκευσι", ReplyKind.Save)]
        [TestCase("Τέλως", ReplyKind.Stop)]
        [TestCase("Επώμενος", ReplyKind.Selected)]
        [TestCase("Επώμενος οκτώ", ReplyKind.Graded)]
        [TestCase("Αναιρεσία", ReplyKind.NotFound)]
        public void CommandsCountHoweverTheyAreSpelled(string transcript, ReplyKind kind)
        {
            Say("Καραγιάννη επτά");
            Assert.AreEqual(kind, Say(transcript).Kind);
        }

        [Test]
        public void ANameThatSoundsLikeACommandIsStillAName()
        {
            string[] names = { "Δήμου Μαρία", "Τέλλος Άγγελος" }, ids = { "3120001", "3120002" };
            Assert.AreEqual(1, dialogue.Hear("Τέλλος", names, ids).Student);
            Assert.AreEqual(ReplyKind.Stop, dialogue.Hear("Τέλος", names, ids).Kind);
        }

        [Test]
        public void UndoOfATypedChangeAsksForNobody()
        {
            Say("Καραγιάννη επτά");
            dialogue.ChangedByHand();
            Expect("Αναίρεση", ReplyKind.Undo);
            Assert.AreEqual(-1, dialogue.Student);
            Expect("επόμενος", ReplyKind.Selected, 3);
        }

        [Test]
        public void Commands()
        {
            Say("Καραγιάννη");
            Expect("Άκυρο", ReplyKind.Cancelled);
            Assert.AreEqual(-1, dialogue.Student);
            Say("Παπαδόπουλος");
            Expect("όχι", ReplyKind.Cancelled);
            Assert.IsFalse(dialogue.IsChoosing);
            Expect("Αποθήκευση", ReplyKind.Save);
            Expect("Stop.", ReplyKind.Stop);
        }

        [TestCase("")]
        [TestCase(" ... ")]
        [TestCase("[μουσική]")]
        public void SilenceIsIgnored(string transcript) => Expect(transcript, ReplyKind.None);

        [TestCase("Αυτό δεν μου βγάζει νόημα")]
        [TestCase("thank you very much")]
        public void ChatterSelectsNobody(string transcript) => Expect(transcript, ReplyKind.NotFound);

        [Test]
        public void ALoneGradeDoesNotSelectAnybody()
            => Assert.AreNotEqual(ReplyKind.Selected, Say("επτά").Kind);

        [Test]
        public void ChatterDoesNotPickAShortId()
        {
            string[] numbers = { "1", "2", "3", "4", "", "12", "13" };
            dialogue.Hear("Καραγιάννη", Names, numbers);
            Assert.AreEqual(ReplyKind.NoGrade, dialogue.Hear("περίμενε ένα λεπτό", Names, numbers).Kind);
            Assert.AreEqual(2, dialogue.Student);
            Assert.AreEqual(5, dialogue.Hear("φοιτητής δώδεκα", Names, numbers).Student);
            dialogue.StartOver();
            Assert.AreEqual(ReplyKind.NotFound, dialogue.Hear("wait two minutes", Names, numbers).Kind);
            Assert.AreEqual(1, dialogue.Hear("student 2", Names, numbers).Student);
        }

        [Test]
        public void ARoughMatchHasToBeConfirmed()
        {
            var reply = Say("Κασταντινίδι"); // several letters off
            Assert.AreEqual(ReplyKind.Choose, reply.Kind);
            Expect("ναι", ReplyKind.Selected, 6);
        }

        [TestCase("Octomycy", true)]
        [TestCase("Epta.", true)]
        [TestCase("οκτόμισυ", false)] // only another spelling
        [TestCase("οκτώ και μισή", false)]
        [TestCase("επτά κόμμα πέντε", false)]
        [TestCase("7.5", false)]
        [TestCase("seven and a half", false)]
        public void UnusualSpellingsOfGradesAreGuesses(string transcript, bool isGuess)
        {
            Say("Καραγιάννη");
            var reply = Say(transcript);
            Assert.AreEqual(ReplyKind.Graded, reply.Kind);
            Assert.AreEqual(isGuess, reply.IsGuess);
            if (isGuess) Assert.AreEqual(transcript.Trim('.'), reply.Heard);
        }

        [Test]
        public void AGuessIsRememberedUntilTheStudentIsPicked()
        {
            Assert.AreEqual(ReplyKind.Choose, Say("Παπαδόπουλος Epta").Kind);
            var reply = Say("το δύο");
            Assert.AreEqual(1, reply.Student);
            Assert.IsTrue(reply.IsGuess);

            Say("Παπαδόπουλος επτά");
            Assert.IsFalse(Say("το δύο").IsGuess);
            Assert.IsTrue(Say("Επόμενος, Epta").IsGuess);
            Assert.IsFalse(Say("Καραγιάννη οκτώ").IsGuess);
        }
    }
}
