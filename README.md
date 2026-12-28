# Speech2Sheet – Voice-Based Grading Interface

A cross-platform (Windows/Linux) application that enables **voice-controlled grading** using **offline speech recognition** and **direct Excel file manipulation**.  
This project was developed as part of my **Bachelor Thesis** in the Digital Systems Department, University of Thessaly.

📄 **Official Thesis PDF:**  
[https://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4](http://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4&isAllowed=y)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshot-dark.png">
  <img alt="The app listening for a grade" src="docs/screenshot.png">
</picture>

> 🌐 **Try it in the browser: https://retr0sity.github.io/speak2sheet/** – no installation. The website is on the [`web-version`](https://github.com/retr0sity/speak2sheet/tree/web-version/web) branch.

---

## 📌 Overview

**Speech2Sheet** allows educators to record grades using only their voice—without internet access—while automatically updating Excel spreadsheets.  
The system aims to reduce grading time, minimize human errors, and provide an accessible workflow for educators managing large student datasets.

The application supports:

- Hands-free grading: speak, and the app does the rest
- Offline speech recognition (Greek & English)
- Real-time Excel editing inside Unity
- Automatic saving & undo history
- Student matching using approximate string matching (Levenshtein)
- A clean interface that tells you what to say next
- Cross-platform builds (Windows & Linux)

---

## ✨ Features

- 🎤 **Offline Speech-to-Text** with Cohere Transcribe 2.0 Nano, running on the processor  
- 🇬🇷🇬🇧 **Bilingual Input & Interface** (Greek + English)  
- 📊 **Live gradebook table** that stays fast with long lists  
- 🔎 **Approximate student search** by spelling and sound  
- 🧭 **Automatic detection** of the header row and columns  
- 🙌 **Hands-free listening** that notices when you finish speaking  
- 📝 **Student and grade in one breath**, plus voice commands  
- 🔔 **Short sounds** confirm each step, so you can keep your eyes on the exam paper  
- 🌙 **Light and dark look**, following Windows or your own choice  
- ↩️ **Undo stack** for safe editing  
- 💾 **Auto-Save + Manual Save** options  
- 📁 **Built-in file browser** (Excel files and speech models)  
- ⬆️ **Tells you about new versions**, and installs them by itself on Windows  
- 🖥️ **Works on Windows & Linux**  

---

## 🛠️ Technologies Used

| Component | Technology |
|----------|------------|
| Engine | Unity 6000.4.2f1 |
| Speech Recognition | [transcribe.cpp](https://github.com/handy-computer/transcribe.cpp) 0.6.0 |
| Speech Model | [Cohere Transcribe 2.0 Nano](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano) (Q4_K_M) |
| Excel Reading | ExcelDataReader |
| Excel Writing | NPOI |
| UI Framework | uGUI, TextMeshPro |
| File Dialog | Simple File Browser |
| String Matching | Levenshtein Distance |
| Language Support | Unity Localization |
| Programming Language | C# |

---

## 📦 Installation

### 1. Download the Latest Release

Download the current executable build from the GitHub Releases page:

👉 **[Download Latest Release](https://github.com/retr0sity/speak2sheet/releases/latest)**

### 2. Extract the Folder

Unzip the downloaded `.zip` file.

### 3. Run the Application

**Windows:**  
Run `Speak2Sheet.exe`

**Linux:**  
```bash
chmod +x Speak2Sheet.x86_64
./Speak2Sheet.x86_64
```

No installation required.  
No internet connection required.

### Updates

When a new version is out, an **Update** button appears at the top. On Windows it downloads and installs the new version, without the speech model if that has not changed. On Linux it opens the download page.

For this the app asks GitHub for the latest release when it starts. That is its only connection to the internet, and it sends nothing about you or your gradebooks. You can turn it off in the settings.

---

## 🚀 Usage Guide

### 1. Open Excel File

Press **Open** and choose an `.xls` or `.xlsx` file. The first sheet is used.

The app looks for the header row and the ID, name and grade columns by their titles, in Greek or English (e.g. "ΑΓΜ", "Ονοματεπώνυμο", "Βαθμολογία", "Student ID", "Name", "Grade"). The green panel shows which columns it uses, and the grade column is tinted.

---

### 2. Check the Settings

If a column was not recognised, choose it in **Settings**. Your choice is remembered for that file. You can also set:
- Which columns are shown in the table
- The interface language and, separately, the **speech language** (Greek by default)
- The appearance: light, dark, or automatic, which follows Windows
- Hands-free listening, sounds and automatic saving
- The speech model

Settings are kept between runs.

---

### 3. Grade by Voice

The app starts listening when a gradebook is open. It notices by itself when you finish speaking, so there is nothing to press.

1. Say a student's name or ID, e.g. "Sophia Miller" or "3121114". If several students fit, say the number shown next to the right one, or click it
2. Say the grade, from 0 to 10, e.g. "seven point five" or "επτά κόμμα πέντε" → 7.5

Or say both at once: "Miller seven".

| Say | What happens |
|-----|--------------|
| "Next" / "Επόμενος" | Moves to the next student in the list. "Next, seven" grades them too |
| "Undo" / "Αναίρεση" | Reverts the last grade and asks for it again |
| "Cancel" / "Άκυρο" | Drops the chosen student |
| "Save" / "Αποθήκευση" | Saves the file |
| "Stop" / "Στοπ" | Pauses listening |

A click on the **microphone** or the **Space** bar also pauses and continues. Short sounds tell you whether a grade was written, so you can keep looking at the paper. The microphone is only used while the button is red, and nothing you say leaves the computer.

If you prefer to press a button before and after speaking, switch off **Listen hands-free** in **Settings**. You can also double-click a cell and type. The **Undo** button reverts the last change.

---

### 4. Save

- The file is saved after every change. If you switch that off in **Settings**, use **Save**; the app reminds you before unsaved grades would be lost
- The first save keeps a copy of the original next to it, named `<file>.backup.xlsx` (or `.xls`)
- Close the file in Excel first, because Excel locks it

---

### Older Computers

No graphics card is needed, and the app uses about 400 MB of memory for the speech model. Any processor with AVX is fast enough, which includes most Intel Core and AMD processors since 2011. Without AVX, as in many Pentium and Celeron models, the app still works, but recognition takes several seconds.

---

### Using Another Speech Model (optional)

The release includes `cohere-transcribe-2.0-nano-Q4_K_M.gguf` (335 MB). Other models in the `.gguf` format of transcribe.cpp can be chosen in **Settings**, if they support Greek and English. Whisper `.bin` files from earlier versions no longer work.

---

## 🧪 Building from Source

1. Open the `Speak2Sheet` folder with Unity 6000.4.2f1
2. The speech model is too large for the repository. Download `cohere-transcribe-2.0-nano-Q4_K_M.gguf` from [Hugging Face](https://huggingface.co/handy-computer/cohere-transcribe-2.0-nano-gguf) into `Speak2Sheet/Assets/StreamingAssets/models`
3. Run the tests from **Window → General → Test Runner → EditMode**

---

## 🧠 System Architecture

The application is built with a modular design.

### Core Modules

- **Core** (`Assets/script/Core`)  
  The logic without Unity: reading and writing workbooks, undo, header detection, spoken numbers, student matching, cutting the microphone signal into utterances (`SpeechSegmenter`) and following the conversation (`GradingDialogue`). Covered by automated tests. `SpeechEngine` runs the speech model.

- **ExcelLoader**  
  Opens and saves the workbook and connects it to the interface.

- **SpeechToTextManager**  
  Listens to the microphone, runs the speech model and carries out what was said.

- **UI** (`Assets/script/UI`)  
  The parts of the interface: the table (`GradeTable`), the green panel (`VoicePanel`), settings, colours and the file picker.

- **ColumnSettingsUIManager**  
  Manages dropdowns/toggles for choosing ID/Name/Grade columns.

- **AutoSaveController**  
  Triggers automatic saving after grid modifications.

- **LanguageToggle**  
  Switches between English and Greek through Unity Localization.

### Algorithms Used

- Regex parsing  
- Word-to-number mapping (Greek & English)  
- Levenshtein distance for approximate name/ID matching  
- Phonetic matching, so Greek names are also found from Latin spellings  
- Dynamic thresholding for fuzzy search  
- Row recycling, so only the visible rows of the table exist  

---

## 📚 Thesis Reference

This repository is based on the bachelor thesis:

**“Φωνητική Διεπαφή Καταχώρισης Βαθμολογιών – Voice-Based Grading Interface”**  
University of Thessaly, 2025  

📄 PDF Link:  
https://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4

---

## 🤝 Acknowledgements

- Supervisor: **Fotios Kokkoras**, Assistant Professor  
- University of Thessaly — Digital Systems Department  

---

## 📜 License

Released under the **MIT License**.

Included third-party work: transcribe.cpp and ggml (MIT), Cohere Transcribe 2.0 Nano (Apache 2.0), the Inter typeface (SIL Open Font License 1.1).

---

## 📬 Contact

**Developer:** Ioannis Karkalas  
For questions or suggestions, please open an Issue on GitHub.
