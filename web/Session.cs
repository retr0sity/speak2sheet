using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json.Nodes;
using Speak2Sheet;

/// <summary>
/// What the page can ask for: one open gradebook, the conversation about it, and the microphone signal.
/// The browser has no access to the disk, so the gradebook lives in memory and the page stores its bytes.
/// </summary>
public static partial class Session
{
    private const int SampleRate = 16000;

    private static readonly GradingDialogue dialogue = new GradingDialogue();
    private static readonly LanguageHint languageHint = new LanguageHint();
    private static readonly SpeechSegmenter segmenter = new SpeechSegmenter(SampleRate);
    private static float[] draft;
    private static bool wasDraft;

    private static Gradebook book;
    private static byte[] stored;       // what the real file holds, as far as the page knows
    private static byte[] beingStored;
    private static int changes, storedChanges, beingStoredChanges;
    private static int firstRow, idColumn = 3, nameColumn = 1, gradeColumn = 7;
    private static int? firstNameColumn;
    private static string[][] storedTexts, beingStoredTexts; // what the cells of the real file show

    private static Action afterPractice; // brings back what was open before the tour

    // --- Gradebook ---

    /// <param name="columns">ID, name and grade column chosen earlier for this file, or nothing.</param>
    [JSExport]
    internal static string Open(string fileName, byte[] content, int[] columns)
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        string path = Path.Combine(folder, "gradebook" + Path.GetExtension(fileName));
        File.WriteAllBytes(path, content);
        var opened = Gradebook.Load(path);
        if (book != null) Directory.Delete(Path.GetDirectoryName(book.FilePath), true);
        book = opened;
        stored = content;
        return Show(columns);
    }

    private static string Show(int[] columns)
    {
        var layout = HeaderDetector.Detect(book);
        firstRow = layout.HeaderRow + 1 ?? 0; // without headers show every row, so nobody is left out
        bool chosen = columns.Length == 3;
        idColumn = chosen ? columns[0] : layout.IdColumn ?? idColumn;
        nameColumn = chosen ? columns[1] : layout.NameColumn ?? nameColumn;
        gradeColumn = chosen ? columns[2] : layout.GradeColumn ?? gradeColumn;
        FindFirstNames();
        storedTexts = Texts(book);
        storedChanges = changes;
        dialogue.Reset();
        languageHint.Reset();
        segmenter.Reset();

        var state = State();
        state["recognised"] = chosen || layout.IsComplete;
        return state.ToJsonString();
    }

    /// <summary>Tells what the real file holds when the opened content has unsaved changes from an earlier visit.</summary>
    [JSExport]
    internal static void OpenedUnsaved(byte[] inFile)
    {
        stored = inFile;
        storedTexts = Texts(Gradebook.InMemory(inFile));
        changes++;
    }

    /// <summary>Shows the invented students of the tour until <see cref="ClosePractice"/>.</summary>
    [JSExport]
    internal static string OpenPractice(string language)
    {
        if (afterPractice == null)
        {
            var before = (book, stored, storedTexts, changes, storedChanges, firstRow, idColumn, nameColumn, gradeColumn, firstNameColumn);
            afterPractice = () => (book, stored, storedTexts, changes, storedChanges, firstRow, idColumn, nameColumn, gradeColumn, firstNameColumn) = before;
        }
        book = Practice.Open(language);
        return Show(Array.Empty<int>());
    }

    /// <returns>The gradebook that was open before, or nothing.</returns>
    [JSExport]
    internal static string ClosePractice()
    {
        afterPractice();
        afterPractice = null;
        dialogue.Reset();
        languageHint.Reset();
        segmenter.Reset();
        return book == null ? "" : State().ToJsonString();
    }

    /// <summary>What the tour asks the user to say.</summary>
    [JSExport]
    internal static string[] PracticeWords(string language) => Practice.Words(language);

    [JSExport]
    internal static string PickPractice() => Pick(Practice.Student);

    [JSExport]
    internal static string SetColumns(int id, int name, int grade)
    {
        (idColumn, nameColumn, gradeColumn) = (id, name, grade);
        FindFirstNames();
        dialogue.Reset();
        return State().ToJsonString();
    }

    private static void FindFirstNames()
        => firstNameColumn = firstRow > 0 ? HeaderDetector.FirstNameColumn(book, firstRow - 1, nameColumn) : null;

    /// <summary>Everything the page shows about the gradebook.</summary>
    private static JsonObject State()
    {
        var rows = new JsonArray();
        for (int row = firstRow; row < book.RowCount; row++)
        {
            var cells = new JsonArray();
            for (int column = 0; column < Math.Max(book.ColumnCount, gradeColumn + 1); column++) cells.Add((JsonNode)book.GetText(row, column));
            rows.Add((JsonNode)cells);
        }
        var titles = new JsonArray();
        for (int column = 0; column < Math.Max(book.ColumnCount, gradeColumn + 1); column++)
            titles.Add((JsonNode)(firstRow > 0 ? book.GetText(firstRow - 1, column).Trim() : ""));

        return new JsonObject
        {
            ["rows"] = rows, ["titles"] = titles, ["firstRow"] = firstRow,
            ["id"] = idColumn, ["name"] = nameColumn, ["grade"] = gradeColumn, ["firstName"] = firstNameColumn ?? -1,
            ["canUndo"] = book.CanUndo, ["unsaved"] = changes != storedChanges
        };
    }

    /// <summary>A cell typed by hand.</summary>
    /// <returns>"Rejected", "Unchanged" or "Applied".</returns>
    [JSExport]
    internal static string Edit(int student, int column, string text)
    {
        dialogue.ChangedByHand();
        return Write(student, column, text);
    }

    private static string Write(int student, int column, string text)
    {
        var outcome = book.Edit(student + firstRow, column, text, column == gradeColumn);
        if (outcome == EditOutcome.Applied) changes++;
        return outcome.ToString();
    }

    [JSExport]
    internal static bool UndoByHand()
    {
        dialogue.ChangedByHand();
        return Undo();
    }

    private static bool Undo()
    {
        if (!book.Undo()) return false;
        changes++;
        return true;
    }

    [JSExport]
    internal static string Refresh() => State().ToJsonString();

    /// <summary>The file with all changes. Call <see cref="Stored"/> once it is safely written.</summary>
    [JSExport]
    internal static byte[] Content()
    {
        book.Save(replaceOtherVersion: true); // only to the copy in memory
        beingStored = File.ReadAllBytes(book.FilePath);
        beingStoredChanges = changes;
        beingStoredTexts = Texts(book);
        return beingStored;
    }

    [JSExport]
    internal static void Stored() => (stored, storedTexts, storedChanges) = (beingStored, beingStoredTexts, beingStoredChanges);

    /// <summary>The file with all changes, to keep in the browser in the meantime.</summary>
    [JSExport]
    internal static byte[] Snapshot()
    {
        book.Save(replaceOtherVersion: true);
        return File.ReadAllBytes(book.FilePath);
    }

    /// <summary>What the real file holds.</summary>
    [JSExport]
    internal static byte[] InFile() => stored;

    /// <summary>How many grades and how many other cells differ from the real file.</summary>
    [JSExport]
    internal static int[] CountUnsaved()
    {
        var counts = new int[2];
        var now = Texts(book);
        for (int row = 0; row < now.Length; row++)
            for (int column = 0; column < now[row].Length; column++)
                if (now[row][column] != (storedTexts.ElementAtOrDefault(row)?.ElementAtOrDefault(column) ?? ""))
                    counts[column == gradeColumn ? 0 : 1]++;
        return counts;
    }

    private static string[][] Texts(Gradebook shown)
        => Enumerable.Range(0, shown.RowCount)
            .Select(row => Enumerable.Range(0, shown.ColumnCount).Select(column => shown.GetText(row, column)).ToArray()).ToArray();

    /// <summary>Whether another program changed the file since it was opened or stored.</summary>
    [JSExport]
    internal static bool ChangedElsewhere(byte[] onDisk) => !onDisk.AsSpan().SequenceEqual(stored);

    // --- After an update ---

    /// <summary>What is new since another version, or only in this one if that is empty.</summary>
    [JSExport]
    internal static string WhatsNew(string notes, string before, string installed)
    {
        var all = PatchNotes.Read(notes);
        var shown = before == "" ? all.Where(one => one.Version == installed) : PatchNotes.Since(all, before, installed);
        return new JsonArray(shown.Select(one => (JsonNode)new JsonObject
        {
            ["version"] = one.Version,
            ["sections"] = new JsonArray(one.Sections.Select(section => (JsonNode)new JsonObject
            {
                ["title"] = section.Title,
                ["items"] = new JsonArray(section.Items.Select(item => (JsonNode)item).ToArray())
            }).ToArray())
        }).ToArray()).ToJsonString();
    }

    [JSExport]
    internal static bool IsBigStep(string before, string installed) => PatchNotes.IsBigStep(before, installed);

    // --- Speech ---

    /// <summary>Takes microphone samples (32-bit floats at 16 kHz).</summary>
    /// <returns>An utterance that ended in them, or nothing.</returns>
    [JSExport]
    internal static byte[] Listen(byte[] samples)
    {
        var finished = segmenter.Add(MemoryMarshal.Cast<byte, float>(samples).ToArray());
        wasDraft = finished.Count == 1 && finished[0] == draft;
        return finished.Count == 0 ? Array.Empty<byte>() : Bytes(finished.SelectMany(utterance => utterance).ToArray());
    }

    /// <summary>Whether the utterance that just ended is the one <see cref="Draft"/> returned last.</summary>
    [JSExport]
    internal static bool WasDraft() => wasDraft;

    /// <summary>The utterance so far when a new pause suggests that it is complete, so that recognising it can start early.</summary>
    [JSExport]
    internal static byte[] Draft()
    {
        if (segmenter.Draft == null || segmenter.Draft == draft) return Array.Empty<byte>();
        draft = segmenter.Draft;
        return Bytes(draft);
    }

    /// <summary>How long a silence has to be to end an utterance.</summary>
    [JSExport]
    internal static void SetPause(double seconds) => segmenter.PauseSeconds = seconds;

    [JSExport]
    internal static bool IsSpeaking() => segmenter.IsSpeaking;

    [JSExport]
    internal static void StopListening() => segmenter.Reset();

    [JSExport]
    internal static bool HasSpeech(byte[] samples)
        => SpeechDetector.HasSpeech(MemoryMarshal.Cast<byte, float>(samples).ToArray(), SampleRate);

    private static byte[] Bytes(float[] samples) => MemoryMarshal.AsBytes<float>(samples).ToArray();

    // --- Grading ---

    /// <summary>Decides what was said and carries it out in the gradebook.</summary>
    /// <param name="language">The speech language that is set, "el" or "en".</param>
    [JSExport]
    internal static string Hear(string transcript, string language)
    {
        var reply = dialogue.Hear(transcript, Names(), book.GetColumn(idColumn, firstRow));
        bool understood = reply.Kind != ReplyKind.None && reply.Kind != ReplyKind.NoGrade && reply.Kind != ReplyKind.NotFound;
        var result = Carry(reply);
        result["languageHint"] = languageHint.Hear(transcript, language, understood, Names()).ToString();
        return result.ToJsonString();
    }

    [JSExport]
    internal static void SpeechLanguageChanged() => languageHint.Reset();

    /// <summary>The user clicked one of the candidates.</summary>
    [JSExport]
    internal static string Pick(int student) => Carry(dialogue.Pick(student)).ToJsonString();

    private static JsonObject Carry(Reply reply)
    {
        var result = new JsonObject { ["kind"] = reply.Kind.ToString(), ["heard"] = reply.Heard };
        if (reply.Kind == ReplyKind.Graded)
        {
            string grade = reply.Grade.ToString("0.##", CultureInfo.InvariantCulture);
            result["row"] = reply.Student;
            result["who"] = Names()[reply.Student];
            result["before"] = book.GetText(reply.Student + firstRow, gradeColumn);
            result["grade"] = grade;
            result["isGuess"] = reply.IsGuess;
            result["outcome"] = Write(reply.Student, gradeColumn, grade);
        }
        else if (reply.Kind == ReplyKind.Undo) result["undone"] = Undo();

        result["student"] = dialogue.Student;
        result["studentName"] = dialogue.Student >= 0 ? Names()[dialogue.Student] : "";
        result["choosing"] = dialogue.IsChoosing;
        var names = Names();
        result["candidates"] = new JsonArray(reply.Candidates.Select(student => (JsonNode)new JsonObject
        {
            ["student"] = student, ["name"] = names[student],
            ["id"] = book.GetText(student + firstRow, idColumn), ["grade"] = book.GetText(student + firstRow, gradeColumn)
        }).ToArray());
        return result;
    }

    private static List<string> Names()
    {
        var names = book.GetColumn(nameColumn, firstRow);
        return firstNameColumn.HasValue
            ? names.Zip(book.GetColumn(firstNameColumn.Value, firstRow), (surname, first) => $"{surname.Trim()} {first.Trim()}".Trim()).ToList()
            : names;
    }
}
