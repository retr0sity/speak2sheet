# Speech2Sheet – Voice-Based Grading Interface

A cross-platform (Windows/Linux) application that enables **voice-controlled grading** using **offline speech recognition** and **direct Excel file manipulation**.  
This project was developed as part of my **Bachelor Thesis** in the Digital Systems Department, University of Thessaly.

📄 **Official Thesis PDF:**  
[https://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4](http://ir.lib.uth.gr/xmlui/bitstream/handle/11615/86513/32043.pdf?sequence=4&isAllowed=y)

![The app while it listens for a grade](docs/screenshot.png)

---

## 📌 Overview

**Speech2Sheet** allows educators to record grades using only their voice—without internet access—while automatically updating Excel spreadsheets.  
The system aims to reduce grading time, minimize human errors, and provide an accessible workflow for educators managing large student datasets.

The application supports:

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
- 📝 **Voice-controlled grade entry**  
- ↩️ **Undo stack** for safe editing  
- 💾 **Auto-Save + Manual Save** options  
- 📁 **Built-in file browser** (Excel files and speech models)  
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
- Auto-Save
- The speech model

Settings are kept between runs.

---

### 3. Record

Press the **microphone** or the **Space** bar, speak, and press again to stop. A recording can last up to one minute.

1. Say a student's name or ID (e.g., "Παπαδόπουλος" or "3120052") and pick the right student from the results. The app starts listening for the grade at once
2. Say the grade, from 0 to 10 (e.g., "επτά κόμμα πέντε" or "seven point five" → 7.5) and press again to stop

You can also double-click a cell and type. **Undo** reverts the last change.

---

### 4. Save

- Use **Save** to write the changes back to the file, or enable **Auto-Save** to save after every change
- The first save keeps a copy of the original next to it, named `<file>.backup.xlsx` (or `.xls`)
- Close the file in Excel first, because Excel locks it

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
  The logic without Unity: reading and writing workbooks, undo, header detection, spoken numbers and student matching. Covered by automated tests. `SpeechEngine` runs the speech model.

- **ExcelLoader**  
  Opens and saves the workbook and connects it to the interface.

- **SpeechToTextManager**  
  Handles microphone recording, runs the speech model and turns the transcript into a student or a grade.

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
