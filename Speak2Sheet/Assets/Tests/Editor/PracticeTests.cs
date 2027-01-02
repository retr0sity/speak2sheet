using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class PracticeTests
    {
        [TestCase("el", "Παπαδοπούλου Μαρία")]
        [TestCase("en", "Parker Maria")]
        public void TheWordsOfTheTourDoWhatItSays(string language, string student)
        {
            var book = Practice.Open(language);
            var layout = HeaderDetector.Detect(book);
            Assert.IsTrue(layout.IsComplete);
            Assert.AreEqual(0, layout.HeaderRow);
            var ids = book.GetColumn(layout.IdColumn.Value, 1);
            var names = book.GetColumn(layout.NameColumn.Value, 1);
            Assert.AreEqual(5, names.Count);
            Assert.AreEqual(student, names[Practice.Student]);

            var dialogue = new GradingDialogue();
            var words = Practice.Words(language);
            var reply = dialogue.Hear(words[0], names, ids);
            Assert.AreEqual((ReplyKind.Selected, Practice.Student), (reply.Kind, reply.Student));
            reply = dialogue.Hear(words[1], names, ids);
            Assert.AreEqual((ReplyKind.Graded, 7.5m, false), (reply.Kind, reply.Grade, reply.IsGuess));
            Assert.AreEqual(EditOutcome.Applied, book.Edit(Practice.Student + 1, layout.GradeColumn.Value, "7.5", true));
            Assert.AreEqual(ReplyKind.Undo, dialogue.Hear(words[2], names, ids).Kind);

            reply = new GradingDialogue().Hear(words[0] + " " + words[1], names, ids);
            Assert.AreEqual((ReplyKind.Graded, Practice.Student, 7.5m), (reply.Kind, reply.Student, reply.Grade), "both at once");
        }
    }
}
