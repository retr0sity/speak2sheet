using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    /// <summary>Google Drive with a stand-in for Google: no grade may be lost or end up with somebody else.</summary>
    public class CloudFilesTests : GradebookTestBase
    {
        private FakeGoogle google;
        private CloudFiles cloud;
        private string root;

        [SetUp]
        public void Connect()
        {
            google = new FakeGoogle();
            root = Path.Combine(Folder, "Google Drive");
            cloud = NewSession();
            google.Files["excel"] = new FakeGoogle.StoredFile { Name = "Βαθμοί: Α/Β.xlsx", Type = FakeGoogle.Excel, Content = File.ReadAllBytes(FilePath) };
            google.Files["sheet"] = new FakeGoogle.StoredFile { Name = "Εξεταστική", Type = FakeGoogle.Sheet, Content = File.ReadAllBytes(FilePath) };
        }

        [TearDown]
        public void Close() => google.Dispose();

        private CloudFiles NewSession() => new CloudFiles(Encoding.UTF8.GetBytes(FakeGoogle.Client), google.Addresses, root);

        // The tests wait here instead of being asynchronous themselves, which Unity's test runner does not support everywhere
        private static T Get<T>(Task<T> task) => task.GetAwaiter().GetResult();
        private static DriveProblem? ProblemOf(Task task)
        {
            try { task.GetAwaiter().GetResult(); return null; }
            catch (DriveException e) { return e.Problem; }
        }

        private CloudCopy Choose(string id)
        {
            google.Picks = id;
            return Get(cloud.Choose(google.Browse, "Τέλος <b>", () => { }, CancellationToken.None));
        }

        private static void Write(CloudCopy copy, int row, string grade)
        {
            var book = Gradebook.Load(copy.FilePath);
            Assert.AreEqual(EditOutcome.Applied, book.Edit(row, GradeColumn, grade, true));
            book.Save();
        }

        /// <summary>What somebody else does with the file on Google Drive.</summary>
        private void Others(string id, Action<ISheet> change)
        {
            var workbook = WorkbookFactory.Create(new MemoryStream(google.Files[id].Content));
            change(workbook.GetSheetAt(0));
            var saved = new MemoryStream();
            workbook.Write(saved, true);
            google.Files[id].Content = saved.ToArray();
        }

        private ICell OnDrive(string id, int row, int column = GradeColumn)
            => WorkbookFactory.Create(new MemoryStream(google.Files[id].Content)).GetSheetAt(0).GetRow(row)?.GetCell(column);

        [Test]
        public void ChoosingAFileMakesACopyWithItsName()
        {
            var copy = Choose("excel");
            Assert.AreEqual("Βαθμοί_ Α_Β.xlsx", Path.GetFileName(copy.FilePath));
            CollectionAssert.AreEqual(google.Files["excel"].Content, File.ReadAllBytes(copy.FilePath));
            CollectionAssert.AreEqual(new[] { "user1001@example.com" }, cloud.Accounts());
            Assert.AreEqual(copy.FilePath, NewSession().Find(copy.FilePath).FilePath);
            Assert.IsNull(cloud.Find(FilePath));

            string page = google.Log.Single(l => l.StartsWith("browser"));
            StringAssert.Contains("scope=https%3A%2F%2Fwww.googleapis.com%2Fauth%2Fdrive.file&", page);
            StringAssert.Contains("trigger_onepick=true", page);
            Assert.IsTrue(SpinWait.SpinUntil(() => google.LastPage != null, 5000));
            StringAssert.StartsWith("404", google.LastPage);              // a wrong address gets nothing
            StringAssert.Contains("&lt;b&gt;", google.LastPage);
        }

        [Test]
        public void ThePermissionIsNotReadableInTheFile()
        {
            Choose("excel");
            string file = Directory.GetFiles(root, "*.account").Single();
            if (Path.DirectorySeparatorChar == '\\') StringAssert.DoesNotContain("refresh", Encoding.UTF8.GetString(File.ReadAllBytes(file)));
            else Assert.AreEqual("refresh1001", File.ReadAllText(file).Split('\n')[0]);
        }

        [TestCase("excel")]
        [TestCase("sheet")]
        public void GradesReachGoogleDrive(string id)
        {
            var copy = Choose(id);
            Write(copy, Ungraded, "8.5");
            Assert.IsFalse(Get(cloud.Upload(copy)));
            Assert.AreEqual(8.5, OnDrive(id, Ungraded).NumericCellValue);
            Assert.AreEqual(CellType.Formula, OnDrive(id, Average).CellType);
            Assert.AreEqual("00459", OnDrive(id, Ungraded, IdColumn).StringCellValue);

            Write(copy, Ungraded, "");                                     // taken back
            Write(copy, NumericGrade, "ΑΠΩΝ");
            Assert.IsFalse(Get(cloud.Upload(copy)));
            Assert.AreEqual(CellType.Blank, OnDrive(id, Ungraded)?.CellType ?? CellType.Blank);
            Assert.AreEqual("ΑΠΩΝ", OnDrive(id, NumericGrade).StringCellValue);

            int uploads = google.Files[id].Uploads;
            Assert.IsFalse(Get(cloud.Upload(copy)));
            Assert.AreEqual(uploads, google.Files[id].Uploads, "nothing new, so nothing is uploaded");
        }

        [TestCase("excel")]
        [TestCase("sheet")]
        public void ChangesOfOthersAreKept(string id)
        {
            var copy = Choose(id);
            Write(copy, Ungraded, "8");
            Others(id, sheet => sheet.GetRow(TextGrade).GetCell(GradeColumn).SetCellValue(5.0));
            Assert.IsTrue(Get(cloud.Upload(copy)));
            Assert.AreEqual(8, OnDrive(id, Ungraded).NumericCellValue);
            Assert.AreEqual(5, OnDrive(id, TextGrade).NumericCellValue);

            cloud.Refresh(copy).GetAwaiter().GetResult();                  // opening it again shows both
            var book = Gradebook.Load(copy.FilePath);
            Assert.AreEqual("8", book.GetText(Ungraded, GradeColumn));
            Assert.AreEqual("5", book.GetText(TextGrade, GradeColumn));
        }

        [TestCase("excel")]
        [TestCase("sheet")]
        public void AGradeFollowsTheStudentWhenRowsMove(string id)
        {
            var copy = Choose(id);
            Write(copy, Ungraded, "8");
            Others(id, sheet =>
            {
                sheet.ShiftRows(1, sheet.LastRowNum, 1);
                var row = sheet.CreateRow(1);
                row.CreateCell(IdColumn).SetCellValue("00400");
                row.CreateCell(NameColumn).SetCellValue("ΑΝΔΡΕΟΥ ΑΝΝΑ");
            });
            Assert.IsTrue(Get(cloud.Upload(copy)));
            Assert.AreEqual(8, OnDrive(id, Ungraded + 1).NumericCellValue);
            Assert.AreEqual(CellType.Blank, OnDrive(id, 1)?.CellType ?? CellType.Blank);
        }

        [TestCase("excel")]
        [TestCase("sheet")]
        public void DifferentGradesForOneStudentNeedADecision(string id)
        {
            var copy = Choose(id);
            Write(copy, NumericGrade, "9");
            Others(id, sheet => sheet.GetRow(NumericGrade).GetCell(GradeColumn).SetCellValue(4.0));
            Assert.AreEqual(DriveProblem.SameCells, ProblemOf(cloud.Upload(copy)));
            Assert.AreEqual(4, OnDrive(id, NumericGrade).NumericCellValue);

            Get(cloud.Upload(copy, replace: true));
            Assert.AreEqual(9, OnDrive(id, NumericGrade).NumericCellValue);
        }

        [TestCase("excel")]
        [TestCase("sheet")]
        public void ARearrangedTableIsNeverWrittenTo(string id)
        {
            var copy = Choose(id);
            Write(copy, Ungraded, "8");
            Others(id, sheet => sheet.GetRow(0).GetCell(GradeColumn).SetCellValue("Τηλέφωνο"));
            byte[] theirs = google.Files[id].Content;
            Assert.AreEqual(DriveProblem.OtherLayout, ProblemOf(cloud.Upload(copy, replace: true)));

            Others(id, sheet => { sheet.GetRow(0).GetCell(GradeColumn).SetCellValue("Βαθμός"); sheet.RemoveRow(sheet.GetRow(Ungraded)); });
            Assert.AreEqual(DriveProblem.OtherLayout, ProblemOf(cloud.Upload(copy, replace: true)));

            // The own version can become a file of its own, and work continues there
            cloud.UploadSeparately(copy, "Δικό μου").GetAwaiter().GetResult();
            var own = google.Files.Single(f => f.Key.StartsWith("new"));
            Assert.AreEqual("Δικό μου.xlsx", own.Value.Name);
            Assert.AreEqual(FakeGoogle.Excel, own.Value.Type);
            Write(copy, TextGrade, "3");
            Get(cloud.Upload(copy));
            Assert.AreEqual(8, OnDrive(own.Key, Ungraded).NumericCellValue);
            Assert.AreEqual(3, OnDrive(own.Key, TextGrade).NumericCellValue);
        }

        [Test]
        public void WithoutInternetTheGradesWait()
        {
            var copy = Choose("excel");
            google.Offline = true;
            Write(copy, Ungraded, "8");
            Assert.AreEqual(DriveProblem.Offline, ProblemOf(cloud.Upload(copy)));
            Assert.AreEqual(DriveProblem.Offline, ProblemOf(cloud.Refresh(copy)));
            Assert.AreEqual("8", Gradebook.Load(copy.FilePath).GetText(Ungraded, GradeColumn));
            Assert.AreEqual(DriveProblem.Offline, ProblemOf(cloud.Choose(_ => Assert.Fail("a browser without internet"), "", () => { }, CancellationToken.None)));
            Assert.IsFalse(Get(cloud.Disconnect(null)));

            google.Offline = false;
            cloud = NewSession();                                          // the app was closed in between
            Assert.IsTrue(Get(cloud.UploadAll()));
            Assert.AreEqual(8, OnDrive("excel", Ungraded).NumericCellValue);
        }

        [TestCase("excel", "alt=media", 0.5)]
        [TestCase("excel", "alt=media", 0)]
        [TestCase("sheet", "export", 0)]
        [TestCase("excel", "fields=id", 0.5)]
        [TestCase("excel", "oauth/token", 0.5)]
        public void ACutOffAnswerIsNotTakenForAFile(string id, string request, double part)
        {
            google.Damage = (address, answer) => address.Contains(request) ? answer.Take((int)(answer.Length * part)).ToArray() : answer;
            google.Picks = id;
            Assert.AreEqual(DriveProblem.Offline, ProblemOf(cloud.Choose(google.Browse, "", () => { }, CancellationToken.None)));
            google.Damage = null;
            Assert.IsNotNull(Choose(id));
        }

        [Test]
        public void OpeningAgainUploadsFirst()
        {
            var copy = Choose("excel");
            Write(copy, Ungraded, "8");
            Others("excel", sheet => sheet.GetRow(TextGrade).GetCell(GradeColumn).SetCellValue(5.0));
            copy = Choose("excel");
            cloud.Refresh(copy).GetAwaiter().GetResult();
            Assert.AreEqual(1, Directory.GetDirectories(root).Length);
            Assert.AreEqual("8", Gradebook.Load(copy.FilePath).GetText(Ungraded, GradeColumn));
            Assert.AreEqual("5", Gradebook.Load(copy.FilePath).GetText(TextGrade, GradeColumn));
            Assert.AreEqual(8, OnDrive("excel", Ungraded).NumericCellValue);
        }

        [Test]
        public void GradingGoesOnDuringAnUpload()
        {
            var copy = Choose("excel");
            Write(copy, Ungraded, "8");
            google.BeforeUpload = () => { google.BeforeUpload = null; Write(copy, TextGrade, "4"); };
            Get(cloud.Upload(copy));
            Assert.AreEqual("ΑΠΩΝ", OnDrive("excel", TextGrade).StringCellValue);
            Get(cloud.Upload(copy));
            Assert.AreEqual(4, OnDrive("excel", TextGrade).NumericCellValue);
        }

        [Test]
        public void AnOldPermissionIsRenewed()
        {
            var copy = Choose("excel");
            Write(copy, Ungraded, "8");
            google.ExpireAccess();
            Get(cloud.Upload(copy));

            google.ExpireAccess();
            google.PermissionEnded = true;
            Write(copy, TextGrade, "4");
            Assert.AreEqual(DriveProblem.SignIn, ProblemOf(cloud.Upload(copy)));
            Assert.IsTrue(Get(cloud.ConnectAgain(copy, google.Browse, "", CancellationToken.None)));
            Get(cloud.Upload(copy));
            Assert.AreEqual(4, OnDrive("excel", TextGrade).NumericCellValue);

            google.Account = "2002";
            Assert.AreEqual(DriveProblem.Gone, ProblemOf(cloud.ConnectAgain(copy, google.Browse, "", CancellationToken.None)));
        }

        [Test]
        public void ChangingOnesMindInTheBrowserIsNoError()
        {
            google.ErrorAnswer = "access_denied";
            Assert.IsNull(Choose("excel"));
            google.ErrorAnswer = null;
            Assert.IsNull(Choose(""));
            using (var stop = new CancellationTokenSource(100))
                Assert.Catch<OperationCanceledException>(() => Get(cloud.Choose(_ => { }, "", () => { }, stop.Token)));
            Assert.IsEmpty(cloud.Accounts());
        }

        [Test]
        public void FilesThatCannotBeGradedAreNotOpened()
        {
            google.Files["excel"].ReadOnly = true;
            google.Picks = "excel";
            Assert.AreEqual(DriveProblem.Refused, ProblemOf(cloud.Choose(google.Browse, "", () => { }, CancellationToken.None)));
            google.Files["excel"].ReadOnly = false;
            google.Files["excel"].Trashed = true;
            Assert.AreEqual(DriveProblem.Gone, ProblemOf(cloud.Choose(google.Browse, "", () => { }, CancellationToken.None)));
            google.Files["excel"].Trashed = false;
            google.Files["excel"].Content = Encoding.UTF8.GetBytes("PK but nothing else");
            Assert.AreEqual(DriveProblem.Unsupported, ProblemOf(cloud.Choose(google.Browse, "", () => { }, CancellationToken.None)));
            google.Files["excel"].Content = new byte[5000001];
            Assert.AreEqual(DriveProblem.TooLarge, ProblemOf(cloud.Choose(google.Browse, "", () => { }, CancellationToken.None)));
            Assert.IsEmpty(Directory.GetDirectories(root));
        }

        [TestCase("userRateLimitExceeded", DriveProblem.Offline)]
        [TestCase("backendError", DriveProblem.Offline)]
        [TestCase("insufficientFilePermissions", DriveProblem.Refused)]
        public void RefusalsAreToldApart(string reason, DriveProblem expected)
        {
            var copy = Choose("excel");
            Write(copy, Ungraded, "8");
            google.RefusalReason = reason;
            Assert.AreEqual(expected, ProblemOf(cloud.Upload(copy)));
        }

        [Test]
        public void DisconnectingLeavesNothingBehind()
        {
            var open = Choose("excel");
            Choose("sheet");
            Write(open, Ungraded, "8");
            Assert.IsTrue(Get(cloud.Disconnect(open)));
            Assert.AreEqual(8, OnDrive("excel", Ungraded).NumericCellValue);
            Assert.IsEmpty(cloud.Accounts());
            Assert.IsTrue(google.PermissionEnded);
            Assert.AreEqual(1, Directory.GetDirectories(root).Length, "only the open file stays");
            Assert.AreEqual(DriveProblem.SignIn, ProblemOf(cloud.Refresh(open)));
        }

        [Test]
        public void ACsvFileStaysACsvFile()
        {
            google.Files["csv"] = new FakeGoogle.StoredFile { Name = "a.csv", Type = "text/csv", Content = Encoding.UTF8.GetBytes("ΑΜ;Όνομα;Βαθμός\n1;Άννα;\n2;Νίκος;6,5\n") };
            var copy = Choose("csv");
            Write(copy, 1, "7,5");
            google.Files["csv"].Content = Encoding.UTF8.GetBytes("ΑΜ;Όνομα;Βαθμός\n1;Άννα;\n2;Νίκος;8\n");
            Assert.IsTrue(Get(cloud.Upload(copy)));
            Assert.AreEqual("ΑΜ;Όνομα;Βαθμός\n1;Άννα;7,5\n2;Νίκος;8\n", Encoding.UTF8.GetString(google.Files["csv"].Content));
        }
    }
}
