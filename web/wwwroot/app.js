// The page: shows the gradebook, listens, and passes everything that needs thinking to the app's C# code (Session.cs).
import { canWriteFiles, download, openHandle, pickFile, read, recall, remember, variant, write } from "./files.js";
import { Microphone } from "./microphone.js";
import { forget, keep, leftOver, sayGoodbye } from "./recovery.js";
import { change, columnsFor, isNewHere, setColumnsFor, settings } from "./settings.js";
import { Speech } from "./speech/speech.js";
import { Tour } from "./tour.js";

const $ = (id) => document.getElementById(id);

const SIZES = { normal: 1, large: 1.2, largest: 1.4 };

/** Enlarges the page, and lets it make room like on a smaller screen. */
function showSize() {
  const size = SIZES[settings.textSize] ?? 1, width = innerWidth / size, height = innerHeight / size;
  const { classList, style } = document.documentElement;
  style.setProperty("--size", size);
  classList.toggle("compact", width <= 1100);
  classList.toggle("narrow", width <= 860);
  classList.toggle("tiny", width <= 360);
  classList.toggle("low", height <= 680 && width > 860);
}
addEventListener("resize", showSize);

const texts = await (await fetch("texts.json")).json();
showSize();
const text = (key, ...values) => texts[key][settings.language].replace(/\{(\d)\}/g, (_, i) => values[i]);
$("prompt").textContent = text("loading_page");

let session;
try {
  if ("serviceWorker" in navigator) navigator.serviceWorker.register("service-worker.js").catch(console.warn);
  const { dotnet } = await import("./_framework/dotnet.js");
  const { getAssemblyExports, getConfig } = await dotnet.create();
  session = (await getAssemblyExports(getConfig().mainAssemblyName)).Session;
} catch (e) {
  $("prompt").textContent = text("page_failed");
  throw e;
}

let file;  // { name, content, handle }: content is the original, handle is missing when only copies can be saved
let beforeTour; // { file, book } while file is { name, isPractice } for the tour
let lastGrade; // { student, grade }
let book;  // what Session says about the gradebook
let talk = { student: -1, studentName: "", choosing: false, candidates: [] };

// --- Messages ---

let status = { key: "idle", values: [], isError: false };

function say(key, ...values) {
  status = { key, values, isError: false };
  showStatus();
}

function fail(key, ...values) {
  status = { key, values, isError: true };
  showStatus();
  beep(0.07, 330, 247);
}

function showStatus(content = text(status.key, ...status.values)) {
  $("status").textContent = content;
  if (!["idle", "updated", "speech_needed", "speech_loading", "speech_starting", "speech_ready"].includes(status.key)) $("whatChanged").hidden = true;
  $("status").classList.toggle("error", status.isError);

  // A grade is large, so that a glance is enough. The sentence is then only for screen readers.
  const [student, grade, other] = status.values;
  const graded = {
    wrote: () => student, rewrote: () => text("grade_was", student, other), guessed: () => text("grade_heard", student, other),
  }[status.key];
  $("status").classList.toggle("unseen", Boolean(graded));
  $("graded").hidden = !graded;
  if (!graded) return;
  $("graded").classList.toggle("check", status.key !== "wrote");
  $("graded").replaceChildren(
    Object.assign(document.createElement("strong"), { textContent: grade }),
    Object.assign(document.createElement("span"), { textContent: graded() }));
}

/** Tells the user what to say next. */
function showPrompt() {
  const [prompt, hint, step] = !file ? [text("prompt_open"), text("hint_open"), 0]
    : talk.student >= 0 ? [talk.studentName, text("hint_grade"), 2]
    : talk.choosing ? [text("prompt_choose"), text("hint_choose"), 1]
    : [text("prompt_student"), text("hint_student"), 1];
  $("prompt").textContent = prompt;
  $("hint").textContent = hint;
  document.querySelectorAll(".steps i").forEach((bar, i) => bar.classList.toggle("done", i < step));

  $("results").replaceChildren(...talk.candidates.map(({ student, name, id, grade }, i) => {
    const button = document.createElement("button");
    for (const [tag, content] of [["span", i + 1], ["b", name], ["small", id], ["em", grade]]) button.append(Object.assign(document.createElement(tag), { textContent: content }));
    button.onclick = () => carry(JSON.parse(session.Pick(student)));
    const item = document.createElement("li");
    item.append(button);
    return item;
  }));
  $("tips").hidden = talk.candidates.length > 0;
  document.querySelectorAll("tr.selected").forEach((row) => row.classList.remove("selected"));
  if (talk.student >= 0) showRow(talk.student, "selected");
}

function showTexts() {
  document.documentElement.lang = settings.language;
  document.title = text("page_title");
  for (const element of document.querySelectorAll("[data-text]")) if (element.id !== "prompt") element.textContent = text(element.dataset.text);
  for (const element of document.querySelectorAll("[data-label]")) element.title = element.ariaLabel = text(element.dataset.label);
  $("version").textContent = text("about_version", texts.version);
  $("newsSetting").textContent = text("whats_new_setting", texts.version);
  $("whatChanged").textContent = text("what_changed");
  showPrompt();
  showStatus();
  showLanguageCard();
  tour.update();
  showSummary();
}

// Asks whether the other language is being spoken. Goes away by itself, after enough time to notice it.
const CARD_SECONDS = 15;
let offered; // "el", "en" or nothing
let cardTimer;

function offerLanguage(language) {
  clearTimeout(cardTimer);
  offered = language;
  if (offered) cardTimer = setTimeout(offerLanguage, CARD_SECONDS * 1000);
  showLanguageCard();
}

function showLanguageCard() {
  $("languageCard").replaceChildren();
  if (!offered) return;
  const button = Object.assign(document.createElement("button"), {
    className: "button main", textContent: offered === "el" ? text("use_greek") : text("use_english"),
  });
  button.onclick = () => {
    const greek = offered === "el";
    change("speech", offered);
    speechLanguageChanged();
    if (greek) say("now_greek");
    else say("now_english");
  };
  $("languageCard").append(offered === "el" ? text("ask_greek") : text("ask_english"), button);
}

function speechLanguageChanged() {
  draft = undefined; // was recognised in the language before
  session.SpeechLanguageChanged();
  offerLanguage();
}

// Short tones, so that somebody looking at the exam paper knows what happened
let tones;
function beep(seconds, ...frequencies) {
  if (!settings.sounds) return;
  tones ??= new AudioContext();
  frequencies.forEach((frequency, i) => {
    const tone = new OscillatorNode(tones, { frequency }), volume = new GainNode(tones, { gain: 0 });
    const start = tones.currentTime + i * seconds;
    volume.gain.setValueCurveAtTime(Float32Array.from({ length: 16 }, (_, x) => 0.25 * Math.sin(Math.PI * x / 15)), start, seconds * 0.98);
    tone.connect(volume).connect(tones.destination);
    tone.start(start);
    tone.stop(start + seconds);
  });
}

// --- Table ---

const letter = (column) => (column >= 26 ? letter(Math.floor(column / 26) - 1) : "") + String.fromCharCode(65 + column % 26);

function showTable() {
  const special = { [book.id]: "id", [book.name]: "name", [book.firstName]: "name", [book.grade]: "grade" };
  const columns = book.titles.map((_, i) => i).filter((i) => i in special || book.titles[i] || book.rows.some((row) => row[i]));

  const head = document.createElement("tr");
  head.append(document.createElement("th"), ...columns.map((i) => Object.assign(document.createElement("th"), { textContent: book.titles[i] || letter(i), className: special[i] ?? "" })));
  document.querySelector("thead").replaceChildren(head);

  document.querySelector("tbody").replaceChildren(...book.rows.map((cells, student) => {
    const row = document.createElement("tr");
    row.append(Object.assign(document.createElement("td"), { textContent: student + 1 }), ...columns.map((i) => {
      const cell = Object.assign(document.createElement("td"), { className: special[i] ?? "" });
      const input = Object.assign(document.createElement("input"), { value: cells[i], ariaLabel: `${book.titles[i] || letter(i)}, ${cells[book.name]}` });
      input.dataset.at = `${student},${i}`;
      cell.append(input);
      return cell;
    }));
    return row;
  }));
  if (talk.student >= 0) showRow(talk.student, "selected");
  showSummary();
}

/** Takes over changed values without building the table again. */
function refresh() {
  book = JSON.parse(session.Refresh());
  for (const input of document.querySelectorAll("tbody input")) {
    const [student, column] = input.dataset.at.split(",");
    if (input !== document.activeElement) input.value = book.rows[student][column];
  }
  showSummary();
}

function showSummary() {
  if (!book) return;
  const students = book.rows.filter((row) => row[book.name].trim());
  const graded = students.filter((row) => row[book.grade].trim()).length;
  $("summary").textContent = file.isPractice ? text("practice") : text("summary", graded, students.length);
  $("undo").disabled = !book.canUndo;
  $("save").disabled = false;
}

function showRow(student, className) {
  const row = document.querySelector("tbody").rows[student];
  if (!row) return;
  row.classList.remove(className);
  void row.offsetWidth; // starts the animation again
  row.classList.add(className);
  row.scrollIntoView({ block: "nearest" });
}

document.querySelector("tbody").addEventListener("change", ({ target }) => {
  const [student, column] = target.dataset.at.split(",").map(Number);
  const outcome = session.Edit(student, column, target.value);
  if (outcome === "Rejected") {
    fail("invalid_grade", target.value);
    target.value = book.rows[student][column];
  } else if (outcome === "Applied") {
    refresh();
    target.value = book.rows[student][column];
    afterChange();
  }
});
document.querySelector("tbody").addEventListener("keydown", (event) => {
  if (event.key === "Escape") event.target.value = book.rows[event.target.dataset.at.split(",")[0]][event.target.dataset.at.split(",")[1]];
  const next = { Enter: 1, ArrowDown: 1, ArrowUp: -1 }[event.key];
  if (!next && event.key !== "Escape") return;
  event.preventDefault();
  const [student, column] = event.target.dataset.at.split(",").map(Number);
  event.target.blur();
  document.querySelector(`[data-at="${student + next},${column}"]`)?.focus();
});

// --- Opening and saving ---

async function open(choose) {
  if (!await mayLeave()) return;
  let chosen;
  try {
    chosen = await choose();
  } catch (e) {
    console.error(e);
    return fail("load_failed");
  }
  if (!chosen) return;

  await writing;
  stopListening();
  try {
    book = JSON.parse(session.Open(chosen.name, chosen.unsaved ?? chosen.content, columnsFor(chosen.name)));
    if (chosen.unsaved) {
      session.OpenedUnsaved(chosen.content);
      book = { ...book, ...JSON.parse(session.Refresh()) };
    }
  } catch (e) {
    console.error(e);
    return fail("load_invalid");
  }
  file = chosen;
  lastGrade = chosen.last;
  status.isError = false; // it was about the file before
  toldAboutOtherVersion = originalKept = false;
  utterances.length = 0;
  offerLanguage();
  talk = { student: -1, studentName: "", choosing: false, candidates: [] };
  if (file.handle) remember("last", file.handle);
  const [grades, others] = session.CountUnsaved();
  afterChange();
  showFile();
  if (settings.handsFree && book.recognised && speech.isReady) await startListening();
  if (status.isError) return;
  if (chosen.unsaved) status = { ...describeUnsaved(grades, others), isError: false }, showStatus();
  else say(book.recognised ? "columns_found" : "columns_check", letter(book.id), letter(book.name), letter(book.grade));
}

function showFile() {
  $("empty").hidden = Boolean(file);
  $("tableBox").hidden = !file;
  $("fileName").textContent = file?.name ?? "";
  if (file) showTable();
  else {
    $("summary").textContent = "";
    $("undo").disabled = $("save").disabled = true;
  }
  showPrompt();
  showSettings();
  $("tableBox").scrollTop = 0;
}

let toldAboutOtherVersion = false; // saving again on purpose then replaces it
let originalKept = false;
let writing = Promise.resolve();

/** One after the other, so that an older version never overwrites a newer one. @returns whether it was saved */
function save(onPurpose = true) {
  const saving = writing.then(() => saveNow(onPurpose));
  writing = saving.catch(() => {});
  return saving;
}

async function saveNow(onPurpose) {
  if (!file) return fail("no_file"), false;
  if (file.isPractice) return say("practice"), true;
  if (!file.handle) {
    download(file.name, session.Content());
    session.Stored();
    refresh();
    keepSafe();
    say("downloaded", file.name);
    return true;
  }
  try {
    const { content: onDisk } = await read(await file.handle.getFile());
    const changed = session.ChangedElsewhere(onDisk);
    if (changed && !(onPurpose && toldAboutOtherVersion)) {
      toldAboutOtherVersion = true;
      fail("changed_elsewhere");
      keepSafe();
      return false;
    }
    if (!originalKept) await remember("original", { name: file.name, content: file.content });
    originalKept = true;
    const content = session.Content();
    if (changed) download(variant(file.name, "other"), onDisk);
    await write(file.handle, content);
    session.Stored();
    toldAboutOtherVersion = false;
    refresh();
    keepSafe();
    if (changed) say("other_version_kept", variant(file.name, "other"));
    else if (onPurpose) say("saved");
    return true;
  } catch (e) {
    console.error(e);
    fail("save_failed");
    keepSafe();
    return false;
  }
}

/** Saves, or at least keeps in the browser what is not in the file yet. */
function afterChange() {
  if (settings.autoSave && file.handle && book.unsaved) save(false);
  else keepSafe();
}

/** In case the page does not get to its end: see recovery.js. */
function keepSafe() {
  if (file.isPractice) return;
  const students = book.rows.filter((row) => row[book.name].trim());
  const [grades, others] = book.unsaved ? session.CountUnsaved() : [0, 0];
  const needsContent = book.unsaved || !file.handle;
  keep({
    name: file.name, handle: file.handle, isUnsaved: book.unsaved, grades, others, last: lastGrade,
    graded: students.filter((row) => row[book.grade].trim()).length, students: students.length,
    content: needsContent ? session.Snapshot() : undefined, stored: needsContent ? session.InFile() : undefined,
  });
}

/** "2 grades that had not been saved were recovered." */
const describeUnsaved = (grades, others) => others > 0 ? { key: "recovered_changes", values: [grades + others] }
  : grades === 1 ? { key: "recovered_one", values: [] } : { key: "recovered_grades", values: [grades] };

/** Asks about unsaved changes. @returns whether to go on */
async function mayLeave() {
  await writing;
  if (!book?.unsaved || file.isPractice) return true;
  $("unsaved").returnValue = "cancel";
  $("unsaved").showModal();
  await new Promise((resolve) => $("unsaved").addEventListener("close", resolve, { once: true }));
  return $("unsaved").returnValue === "discard" || $("unsaved").returnValue === "save" && await save();
}

const hasUnsaved = () => Boolean((beforeTour ?? { book }).book?.unsaved);
addEventListener("beforeunload", (event) => { if (hasUnsaved()) event.preventDefault(); });

const pick = () => open(() => pickFile(text("pick_excel")));
$("open").onclick = $("openFirst").onclick = pick;
$("save").onclick = () => save();
$("undo").onclick = () => {
  if (!session.UndoByHand()) return;
  lastGrade = undefined;
  refresh();
  afterChange();
};

const last = canWriteFiles && await recall("last");
if (last) {
  $("lastName").textContent = last.name;
  $("continue").hidden = false;
  $("continue").onclick = () => open(() => openHandle(last));
}

addEventListener("dragover", (event) => event.preventDefault());
addEventListener("drop", (event) => {
  event.preventDefault();
  if (tour.step || document.querySelector("dialog[open]")) return;
  const item = event.dataTransfer.items[0];
  if (item?.kind !== "file") return;
  const dropped = item.getAsFile(), handle = canWriteFiles && item.getAsFileSystemHandle(); // only available right now
  open(async () => (handle ? openHandle(await handle) : read(dropped)));
});

// --- Listening ---

const RATE = 16000, LONGEST = 30, LONGEST_SILENCE = 600; // seconds
const microphone = new Microphone();
let isListening = false;
let lastHeard;      // or when the recording started
let recording = [];
const utterances = [];

const bytes = (samples) => new Uint8Array(samples.buffer, samples.byteOffset, samples.byteLength);
const floats = (content) => new Float32Array(content.slice().buffer);

/** While a window is open or a cell is edited, neither the Space key nor speech is meant for grading. */
const isBusyElsewhere = () => Boolean(document.querySelector("dialog[open]") || tour.isBusy || document.activeElement?.closest("table"));

async function startListening() {
  session.StopListening();
  recording = [];
  isListening = true;
  lastHeard = performance.now();
  showListening();
  try {
    await microphone.start(listen, () => {
      stopListening();
      fail("mic_missing"); // unplugged
    });
  } catch (e) {
    console.error(e);
    stopListening();
    fail(e.name === "NotAllowedError" ? "mic_blocked" : "mic_missing");
  }
}

function stopListening() {
  microphone.stop();
  isListening = false;
  showListening();
}

function showListening() {
  $("record").classList.toggle("listening", isListening);
  $("record").style.setProperty("--loudness", 0);
  $("record").querySelector(".icon").className = "icon " + (isListening ? "stop" : speech.isNeeded ? "download" : "microphone");
  tour.update();
}

function listen(samples) {
  const loudness = Math.sqrt(samples.reduce((sum, x) => sum + x * x, 0) / samples.length);
  $("record").style.setProperty("--loudness", Math.min(1, Math.sqrt(loudness) * 2).toFixed(2));

  const seconds = (performance.now() - lastHeard) / 1000;
  if (!settings.handsFree) {
    recording.push(...samples);
    showStatus(`${text("listening")}  ${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, "0")}`);
    if (seconds >= LONGEST) finishRecording();
    return;
  }
  if (isBusyElsewhere()) return session.StopListening();

  const utterance = session.Listen(bytes(samples));
  if (utterance.length) {
    utterances.push(session.WasDraft() && draft ? draft : speech.transcribe.bind(speech, floats(utterance), settings.speech));
    draft = undefined;
    recognise();
  } else if (!isRecognising && speech.isFast) {
    // Uses the pause after an utterance, which hides most of the time that recognition takes
    const early = session.Draft();
    if (early.length) {
      const transcript = speech.transcribe(floats(early), settings.speech);
      transcript.catch(() => {});
      draft = () => transcript;
    }
  }
  if (session.IsSpeaking()) lastHeard = performance.now();
  else if (seconds >= LONGEST_SILENCE) {
    stopListening();
    say("paused");
  }
}

function finishRecording() {
  stopListening();
  const samples = Float32Array.from(recording);
  if (!session.HasSpeech(bytes(samples))) return fail("no_audio");
  utterances.push(() => speech.transcribe(samples, settings.speech));
  say("transcription");
  recognise();
}

async function onRecordClicked() {
  if (speech.isNeeded) return loadSpeech(true);
  if (!speech.isReady) return;
  if (!file) return last && !$("continue").hidden ? open(() => openHandle(last)) : pick();
  if (!isListening) {
    say("listening");
    await startListening();
  } else if (settings.handsFree) {
    stopListening();
    say("paused");
  } else finishRecording();
}
$("record").onclick = onRecordClicked;

addEventListener("keydown", (event) => {
  if (event.code !== "Space" || event.repeat || isBusyElsewhere() || event.target.closest("button, input, select")) return;
  event.preventDefault();
  onRecordClicked();
});
// A clicked button keeps the focus, and Space would press it again
addEventListener("click", (event) => { if (event.detail) event.target.closest("button")?.blur(); }, { capture: true });

// --- Recognition ---

const speech = new Speech();
let draft; // recognition of what was probably said, started before the pause after it is over
let isRecognising = false;

/** @param isAsked whether the user pressed the microphone for it */
async function loadSpeech(isAsked = false) {
  $("record").classList.add("busy");
  say("speech_starting");
  try {
    await speech.load((progress) => progress < 1 ? say("speech_loading", Math.floor(progress * 100)) : say("speech_starting"));
    $("whatChanged").hidden ? say("speech_ready") : say("updated", texts.version);
    showListening();
    if (file && settings.handsFree && book.recognised && (isAsked || !tour.step)) await startListening();
  } catch (e) {
    console.error(e);
    fail("speech_unavailable");
  } finally {
    $("record").classList.remove("busy");
    showListening();
  }
}

async function recognise() {
  if (isRecognising) return;
  isRecognising = true;
  $("record").classList.add("busy");
  const from = file;
  try {
    while (utterances.length && from === file) {
      const transcript = await utterances.shift()();
      if (from !== file) break;
      const reply = JSON.parse(session.Hear(transcript, settings.speech));
      carry(reply);
      if (reply.languageHint === "Show") offerLanguage(settings.speech === "el" ? "en" : "el");
      else if (reply.languageHint === "Hide") offerLanguage();
    }
  } catch (e) {
    console.error(e);
    stopListening();
    fail("recognition_failed");
  } finally {
    isRecognising = false;
    $("record").classList.remove("busy");
    if (utterances.length) recognise();
  }
}

// --- Grading ---

function carry(reply) {
  show(reply);
  tour.onCarried(reply.kind);
}

/** Shows what was understood; Session has already carried it out. */
function show(reply) {
  const selected = () => beep(0.08, 660);
  if (reply.kind !== "None" && reply.kind !== "NoGrade" && reply.kind !== "NotFound") {
    talk = reply;
    showPrompt();
  }
  switch (reply.kind) {
    case "None":
      if (!settings.handsFree) fail("no_audio");
      return;
    case "NoGrade":
      return fail("tryagain");
    case "NotFound":
      return fail("no_results", reply.heard);
    case "Choose":
      say("heard", reply.heard);
      return selected();
    case "Selected":
      say(isListening ? "listening" : "idle");
      selected();
      break;
    case "Graded": {
      if (reply.outcome === "Rejected") return fail("invalid_grade", reply.grade);
      const replaces = reply.before !== "" && reply.before !== reply.grade;
      if (replaces) say("rewrote", reply.who, reply.grade, reply.before);
      else if (reply.isGuess) say("guessed", reply.who, reply.grade, reply.heard);
      else say("wrote", reply.who, reply.grade);
      if (!file.isPractice) lastGrade = { student: reply.who, grade: reply.grade };
      refresh();
      showRow(reply.row, "flash");
      if (replaces || reply.isGuess) beep(0.055, 880, 587, 880); // deserves a look
      else beep(0.07, 660, 990);
      if (reply.outcome === "Applied") afterChange();
      return;
    }
    case "Undo":
      say(reply.undone ? "undone" : "nothing_to_undo");
      refresh();
      selected();
      if (reply.undone) {
        if (!file.isPractice) lastGrade = undefined;
        afterChange();
      }
      break;
    case "Cancelled":
      say("cancel");
      return selected();
    case "Save":
      save();
      return;
    case "Stop":
      stopListening();
      return say("paused");
  }
  // The grade comes next: without hands-free listening, at least save the click for it
  if (reply.student >= 0 && !isListening && !settings.handsFree && !tour.step) startListening();
}

// --- Settings ---

const form = $("settings").querySelector("form");
const darkComputer = matchMedia("(prefers-color-scheme: dark)");

function showLook() {
  document.documentElement.classList.toggle("dark", settings.look === "dark" || settings.look === "auto" && darkComputer.matches);
}
darkComputer.onchange = showLook;

const PAUSES = { short: 0.6, normal: 0.9, long: 1.5 }; // seconds
const usePause = () => session.SetPause(PAUSES[settings.pause] ?? PAUSES.normal);

const tabs = [...document.querySelectorAll("[role=tab]")];
function showTab(chosen) {
  for (const tab of tabs) {
    tab.ariaSelected = String(tab === chosen);
    tab.tabIndex = tab === chosen ? 0 : -1;
    $(tab.getAttribute("aria-controls")).classList.toggle("shown", tab === chosen);
  }
}
tabs.forEach((tab, i) => {
  tab.onclick = () => showTab(tab);
  tab.onkeydown = ({ key }) => {
    const step = { ArrowLeft: -1, ArrowRight: 1 }[key];
    if (!step) return;
    const next = tabs.at((i + step) % tabs.length);
    showTab(next);
    next.focus();
  };
});

function showSettings() {
  for (const name of ["language", "speech", "look", "textSize", "pause"]) form.elements[name].value = settings[name];
  for (const name of ["handsFree", "sounds", "autoSave"]) form.elements[name].checked = settings[name];
  $("columns").hidden = !book;
  if (book)
    for (const name of ["id", "name", "grade"]) {
      form.elements[name].replaceChildren(...book.titles.map((title, i) => new Option(title ? `${letter(i)} · ${title}` : letter(i), i)));
      form.elements[name].value = book[name];
    }
  const onlyCopies = file ? !file.handle : !canWriteFiles;
  $("autoSaveRow").hidden = onlyCopies;
  $("noDirectSave").hidden = !onlyCopies;
}

form.addEventListener("change", ({ target: { name, type, value, checked } }) => {
  if (["id", "name", "grade"].includes(name)) {
    const columns = ["id", "name", "grade"].map((column) => Number(form.elements[column].value));
    setColumnsFor(file.name, columns);
    book = JSON.parse(session.SetColumns(...columns));
    talk = { student: -1, studentName: "", choosing: false, candidates: [] };
    showTable();
    return showPrompt();
  }
  change(name, type === "checkbox" ? checked : value);
  if (name === "language") showTexts();
  if (name === "speech") speechLanguageChanged();
  if (name === "look") showLook();
  if (name === "textSize") showSize();
  if (name === "pause") usePause();
  if (name === "handsFree") stopListening();
  if (name === "autoSave" && checked && book?.unsaved) save(false);
});

$("settingsButton").onclick = async () => {
  showSettings();
  showTab(tabs[0]);
  $("settings").showModal();
  $("originalRow").hidden = !await recall("original");
};
$("original").onclick = async () => {
  const { name, content } = await recall("original");
  download(variant(name, "backup"), content);
};
$("aboutButton").onclick = () => $("about").showModal();
// A click beside a window closes it
for (const id of ["settings", "about", "news"]) $(id).addEventListener("pointerdown", (event) => { if (event.target === $(id)) $(id).close(); });

// --- Tour ---

const tour = new Tour({
  text,
  words: () => session.PracticeWords(settings.speech),
  hasStudent: () => talk.student >= 0,
  pick: () => carry(JSON.parse(session.PickPractice())),
  hear: (words) => carry(JSON.parse(session.Hear(words, settings.speech))),
  stopListening,
  finishText: () => beforeTour?.file ? text("tour_return") : text("tour_finish"),
  info(step) {
    if (step === 1 && speech.isNeeded) return text("tour_text_1_download", Math.round(speech.missingBytes / 1e6));
    if (step === 1 && !speech.isReady) return text("tour_text_1_wait");
    return text("tour_text_" + step + ((step === 2 || step === 3) && !isListening ? "_press" : ""));
  },
  onEnd(isFinished) {
    const previous = beforeTour.file;
    beforeTour = undefined;
    const state = session.ClosePractice();
    openInTour(previous, state && JSON.parse(state));
    if (isFinished && !previous) pick();
  },
});

function openInTour(shown, state) {
  stopListening();
  utterances.length = 0;
  offerLanguage();
  talk = { student: -1, studentName: "", choosing: false, candidates: [] };
  file = shown;
  book = state || undefined;
  showFile();
  status = speech.isNeeded ? speechNeeded() : { key: "idle", values: [], isError: false };
  showStatus();
}

const speechNeeded = () => ({ key: "speech_needed", values: [Math.round(speech.missingBytes / 1e6)], isError: false });

async function startTour() {
  if (!await mayLeave()) return;
  beforeTour = { file, book };
  openInTour({ name: text("practice_file"), isPractice: true }, JSON.parse(session.OpenPractice(settings.speech)));
  tour.start();
}

$("tourStart").onclick = () => {
  $("settings").close();
  startTour();
};

function welcome() {
  const choice = $("welcome").querySelector("form");
  choice.elements.language.value = settings.language;
  choice.onchange = ({ target }) => {
    change("language", target.value);
    showTexts();
  };
  $("welcome").addEventListener("close", () => {
    if ($("welcome").returnValue !== "try") return;
    change("speech", settings.language); // whoever reads the page in a language probably speaks it
    speechLanguageChanged();
    startTour();
  }, { once: true });
  $("welcome").showModal();
}

// --- What is new ---

/** @param before the version used last, or "" for the notes of this version only */
function showNews(before) {
  const create = (tag, content, ...children) => {
    const element = Object.assign(document.createElement(tag), { textContent: content });
    element.append(...children);
    return element;
  };
  const shown = JSON.parse(session.WhatsNew(texts.notes[settings.language], before, texts.version));
  $("newsTitle").textContent = text("whats_new_title", texts.version);
  $("newsPage").href = "https://github.com/retr0sity/speak2sheet/releases/tag/v" + texts.version;
  $("notes").replaceChildren(...shown.flatMap(({ version, sections }) => [
    ...(version === texts.version ? [] : [create("h3", text("whats_new_version", version))]),
    ...sections.flatMap(({ title, items }) => [create("h3", title), create("ul", "", ...items.map((item) => create("li", item)))]),
  ]));
  $("news").showModal();
}
$("newsShow").onclick = () => showNews("");

// --- After a sudden end ---

function offerToContinue(left) {
  $("resumeText").textContent = left.wasSudden ? text("resume_text") : text("resume_text_unsaved");
  $("resumeFile").textContent = left.name;
  $("resumeCount").textContent = text("summary", left.graded, left.students);
  $("resumeLast").textContent = left.last ? text("resume_last", left.last.student, left.last.grade) : "";
  const { key, values } = describeUnsaved(left.grades, left.others);
  $("resumeUnsaved").textContent = left.isUnsaved ? text(key, ...values) : "";
  $("resume").oncancel = (event) => event.preventDefault(); // either answer does something with the grades
  $("resume").addEventListener("close", () => {
    if ($("resume").returnValue === "continue") return open(() => openLeft(left));
    forget();
    if (!left.isUnsaved) return pick();
    const name = variant(left.name, "recovered"); // nothing is thrown away
    download(name, left.content);
    say("resume_kept", name);
  }, { once: true });
  $("resume").showModal();
}

async function openLeft({ name, handle, content, stored, isUnsaved, last }) {
  if (!content) {
    const opened = await openHandle(handle);
    return opened && { ...opened, last };
  }
  const real = handle && await openHandle(handle).catch(console.warn); // may be gone, and then only a copy can be saved
  return { name, handle: real?.handle, content: stored, unsaved: isUnsaved ? content : undefined, last };
}

// --- Start ---

showLook();
showSettings();
usePause();
await speech.prepare();
// Without a graphics card it needs several processor threads, which the browser only allows
// once the service worker answers for the page. That is from the second time the page loads.
if (speech.device === "cpu" && !crossOriginIsolated && navigator.serviceWorker && !sessionStorage.getItem("reloaded")) {
  await Promise.race([navigator.serviceWorker.ready, new Promise((resolve) => setTimeout(resolve, 3000))]);
  sessionStorage.setItem("reloaded", "yes");
  location.reload();
  await new Promise(() => {}); // what follows is for the page after that
}
if (speech.isNeeded) status = speechNeeded();
showTexts();
showListening();
if (!speech.isNeeded) loadSpeech();

const left = await leftOver();
addEventListener("pagehide", sayGoodbye);
const before = settings.version || (isNewHere && !last ? "" : "1.6.0"); // the version before this was noted
if (left) offerToContinue(left); // one thing at a time; what is new comes at the next visit
else {
  if (!before) welcome();
  else if (session.IsBigStep(before, texts.version)) showNews(before);
  else if (before !== texts.version) {
    say("updated", texts.version);
    $("whatChanged").hidden = false;
    $("whatChanged").onclick = () => showNews(before);
  }
  change("version", texts.version);
}
