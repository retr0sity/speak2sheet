# Speak2Sheet: Voice-Based Grading Interface

Speak2Sheet is an application for Windows and Linux that lets educators enter grades into spreadsheets by voice, in Greek or English. Speech is recognised on the computer itself, without an internet connection.

It was developed as a bachelor thesis at the Department of Digital Systems, University of Thessaly, where it is called *Speech2Sheet*: [Φωνητική Διεπαφή Καταχώρισης Βαθμολογιών (Voice-Based Grading Interface)](http://hdl.handle.net/11615/86513), 2025.

**[Download for Windows or Linux](https://github.com/retr0sity/speak2sheet/releases/latest)** | **[Use it in the browser](https://retr0sity.github.io/speak2sheet/)**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshot-dark.png">
  <img alt="The app listening for a grade" src="docs/screenshot.png">
</picture>

## Overview

Transferring grades from exam papers to a spreadsheet is slow and prone to errors. With Speak2Sheet, the educator says a student's name and grade while looking at the paper, and the application finds the student and fills in the cell.

- **Hands-free grading.** The application notices when the speaker has finished, and understands a student and a grade in one sentence as well as commands such as "next" and "undo".
- **Offline speech recognition** in Greek and English, on an ordinary processor.
- **Tolerant student search** by spelling and by sound, so that small recognition errors do not matter.
- **Automatic detection** of the header row and of the ID, name and grade columns.
- **Safe editing.** Every change can be undone, the original file is kept as a backup, and changes made by another program are never overwritten without notice. After a power cut, the application offers to continue from the last grade.
- **Audible confirmation** of every step, so that the eyes can stay on the paper.
- **Interface** in Greek and English, with a light and a dark appearance.

A version that runs in the browser is developed on the [`web-version`](https://github.com/retr0sity/speak2sheet/tree/web-version/web) branch.

## Technologies

| Component | Technology |
|----------|------------|
| Engine | Unity 6000.4.2f1, C# |
| Speech recognition | [transcribe.cpp](https://github.com/handy-computer/transcribe.cpp) 0.6.0 |
| Speech model | [Cohere Transcribe 2.0 Nano](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano) (Q4_K_M) |
| Reading and writing spreadsheets | ExcelDataReader and NPOI for Excel files, own code for OpenDocument and CSV |
| Interface | uGUI, TextMeshPro, Unity Localization, Simple File Browser |

## Choice of Speech Model

The thesis compared Google Cloud Speech-to-Text, OpenAI Whisper and Kaldi (section 2.2) and chose Whisper, through whisper.cpp (section 3.1.2). It is accurate without training a model of one's own, works offline, and is portable C/C++ code that can be built into a Unity application. Versions up to 1.1 used it, as the thesis describes.

Since version 1.2 the application uses Cohere Transcribe 2.0 Nano, which was published in December 2026, after the thesis. The requirements have not changed, and the new model meets them as well: it works offline, supports Greek and English, needs no training, runs on an ordinary processor through a C/C++ library, and has an open licence (Apache 2.0). The reason for the change is its accuracy in Greek:

| Word error rate in Greek (lower is better) | Whisper | Cohere Transcribe 2.0 Nano |
|---|---|---|
| Measured for this project, as used in the application | 38.0% (`small`, q8_0) | 8.9% (Q4_K_M) |
| Published by [Cohere](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano) on FLEURS | 11.1% (`large-v3`), 9.5% (`large-v3-turbo`) | 7.4% |

The first row comes from 40 recordings (889 words) of Greek speakers in the public [FLEURS](https://huggingface.co/datasets/google/fleurs) dataset, ignoring capital letters and punctuation. It is a small sample of read sentences, not of grading sessions. Whisper `small` was the model included with the application; the larger Whisper models are more accurate, but need several times the memory and computing time, and were not measured here. The second row was measured by the developer of the new model and not independently.

In addition, the model now stays loaded while the application runs. Before, a separate program was started for every recording.

## Installation

1. Download the archive for your system from the [latest release](https://github.com/retr0sity/speak2sheet/releases/latest) and extract it.
2. On Windows, run `Speak2Sheet.exe`. On Linux:

   ```bash
   chmod +x Speak2Sheet.x86_64
   ./Speak2Sheet.x86_64
   ```

### Updates

When a new version is out, an **Update** button appears at the top. On Windows it downloads and installs the new version, without the speech model if that has not changed. On Linux it opens the download page.

For this the app asks GitHub for the latest release when it starts. That is its only connection to the internet, and it sends nothing about you or your gradebooks. You can turn it off in the settings. After an update the app shows once what changed, and **Settings** has the same notes. They come with the app.

## Usage

The first start offers a tour of about one minute, in which you grade invented students. Nothing from it is saved. You can start it again in **Settings**. The interface is in Greek if the system is, and otherwise in English.

### 1. Open a Gradebook

Press **Open** and choose a file. The first sheet is used.

| Program | Files |
|---|---|
| Microsoft Excel | `.xlsx`, `.xlsm` (macros are kept), `.xls` |
| LibreOffice, OpenOffice | `.ods`, `.fods`, or the Excel formats |
| Google Sheets | Choose *File > Download* and then `.xlsx` or `.ods`. Upload the graded file afterwards |
| Apple Numbers | Choose *File > Export To > Excel*. `.numbers` files cannot be opened |
| Any other program | `.csv` and `.tsv`. Separator, encoding and decimal sign are recognised and kept |

Files with a password and Excel's binary `.xlsb` format have to be saved as `.xlsx` first.

**Files in the cloud.** A gradebook in a folder that OneDrive synchronises can be opened like any other file, and OneDrive uploads every saved grade. This also works with university accounts, and Speak2Sheet itself needs no account. If a newer version arrives while the file is open, Speak2Sheet does not overwrite it without asking. Two people should nevertheless not grade the same file at the same time. Please check whether the rules of your institution allow student data to be stored there.

The app looks for the header row and the ID, name and grade columns by their titles, in Greek or English (e.g. "ΑΓΜ", "Ονοματεπώνυμο", "Βαθμολογία", "Student ID", "Name", "Grade"). The green panel shows which columns it uses, and the grade column is tinted.

### 2. Check the Settings

If a column was not recognised, choose it in **Settings**. Your choice is remembered for that file. You can also set:
- Which columns are shown in the table
- The interface language and, separately, the **speech language** (Greek by default). If you appear to be speaking the other one, the app asks whether to switch
- The appearance: light, dark, or automatic, which follows Windows
- Hands-free listening, sounds and automatic saving
- The speech model
- Under **Accessibility**, the text size and the pause that ends a sentence. A long pause helps if the app cuts you off while you are speaking

Settings are kept between runs.

### 3. Grade by Voice

The app starts listening when a gradebook is open. It notices by itself when you finish speaking, so there is nothing to press.

1. Say a student's name or ID, e.g. "Sophia Miller" or "3121114". If several students fit, say the number shown next to the right one, or click it
2. Say the grade, from 0 to 10, e.g. "seven point five" or "επτά κόμμα πέντε" for 7.5

Or say both at once: "Miller seven".

| Say | What happens |
|-----|--------------|
| "Next" / "Επόμενος" | Moves to the next student in the list. "Next, seven" grades them too |
| "Undo" / "Αναίρεση" | Reverts the last grade and asks for it again |
| "Cancel" / "Άκυρο" | Drops the chosen student |
| "Save" / "Αποθήκευση" | Saves the file |
| "Stop" / "Στοπ" | Pauses listening |

A click on the **microphone** or the **Space** bar also pauses and continues. Short sounds tell you whether a grade was written, so you can keep looking at the paper. A different sound means that the grade deserves a look, because it replaced another one or was spelled unusually by the speech recognition. The last grade is shown in large text. The microphone is only used while the button is red, and nothing you say leaves the computer.

If you prefer to press a button before and after speaking, switch off **Listen hands-free** in **Settings**. You can also double-click a cell and type. The **Undo** button reverts the last change.

### 4. Save

- The file is saved after every change. If you switch that off in **Settings**, use **Save**; the app reminds you before unsaved grades would be lost
- The first save keeps a copy of the original next to it, for example `grades.backup.xlsx`
- If the computer turns off while a gradebook is open, the app offers to continue with it at the next start and brings back grades that were not saved yet. For this it notes the open file, the last grade and the unsaved changes in your user folder on this computer. The note is deleted when you close the app. If you choose another file instead, unsaved grades are kept for up to 60 days, until you open that gradebook again
- Close the file in Excel first, because Excel locks it
- Formulas such as averages are updated

### Older Computers

No graphics card is needed, and the app uses about 400 MB of memory for the speech model. Any processor with AVX is fast enough, which includes most Intel Core and AMD processors since 2011. Without AVX, as in many Pentium and Celeron models, the app still works, but recognition takes several seconds.

### Using Another Speech Model (optional)

The release includes `cohere-transcribe-2.0-nano-Q4_K_M.gguf` (335 MB). Other models in the `.gguf` format of transcribe.cpp can be chosen in **Settings**, if they support Greek and English. Whisper `.bin` files from earlier versions no longer work.

## Building from Source

1. Open the `Speak2Sheet` folder with Unity 6000.4.2f1
2. The speech model is too large for the repository. Download `cohere-transcribe-2.0-nano-Q4_K_M.gguf` from [Hugging Face](https://huggingface.co/handy-computer/cohere-transcribe-2.0-nano-gguf) into `Speak2Sheet/Assets/StreamingAssets/models`
3. Run the tests from **Window > General > Test Runner > EditMode**

## System Architecture

### Modules

- **Core** (`Assets/script/Core`): The logic without Unity: reading and writing spreadsheets (`Gradebook`, with one `Spreadsheet` class per format), undo, header detection, spoken numbers, student matching, cutting the microphone signal into utterances (`SpeechSegmenter`) and following the conversation (`GradingDialogue`). Covered by automated tests. `SpeechEngine` runs the speech model.
- **ExcelLoader**: Opens and saves the workbook and connects it to the interface.
- **SpeechToTextManager**: Listens to the microphone, runs the speech model and carries out what was said.
- **UI** (`Assets/script/UI`): The parts of the interface: the table (`GradeTable`), the green panel (`VoicePanel`), settings, colours and the file picker.
- **ColumnSettingsUIManager**: Manages dropdowns/toggles for choosing ID/Name/Grade columns.
- **AutoSaveController**: Triggers automatic saving after grid modifications.
- **LanguageToggle**: Switches between English and Greek through Unity Localization.

### Algorithms

- Regex parsing
- Word-to-number mapping (Greek & English)
- Levenshtein distance for approximate name/ID matching
- Phonetic matching, so Greek names are also found from Latin spellings
- Dynamic thresholding for fuzzy search
- Row recycling, so only the visible rows of the table exist

## Thesis

I. Karkalas, "Φωνητική Διεπαφή Καταχώρισης Βαθμολογιών" [Voice-Based Grading Interface], bachelor thesis, Department of Digital Systems, School of Technology, University of Thessaly, Larissa, Greece, 2025. Available: http://hdl.handle.net/11615/86513 ([PDF](http://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4&isAllowed=y), in Greek)

Supervisor: Fotios Kokkoras, Assistant Professor

## License

Released under the **MIT License**.

Included third-party work: transcribe.cpp and ggml (MIT), Cohere Transcribe 2.0 Nano (Apache 2.0), the Inter typeface (SIL Open Font License 1.1).

## Contact

Developer: [Ioannis Karkalas](mailto:ioannis.karkalas.cs@gmail.com)

Questions, suggestions and error reports are also welcome as an [issue](https://github.com/retr0sity/speak2sheet/issues).

**Report a problem** in the settings of the app prepares an email or an issue with the version of the app, the operating system and the name of the included speech model. Nothing about the gradebook is added. The text opens in Gmail, in your mail program or on GitHub, where it can be read and changed, and it is only sent if you send it. It can also be copied and sent in any other way. Issues on GitHub are public, so please leave out names and grades of students.
