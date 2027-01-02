// Settings kept in this browser.
const defaults = {
  language: navigator.language.startsWith("el") ? "el" : "en", speech: "el", look: "auto",
  handsFree: true, sounds: true, autoSave: true, textSize: "normal", pause: "normal", columns: {},
  version: "", // of the website, when it was used last
};

const load = () => {
  try {
    return JSON.parse(localStorage.getItem("settings")) ?? {};
  } catch {
    return {};
  }
};

const saved = load();
export const isNewHere = Object.keys(saved).length === 0;
export const settings = { ...defaults, ...saved };

export function change(name, value) {
  settings[name] = value;
  try {
    localStorage.setItem("settings", JSON.stringify(settings));
  } catch { /* not kept, for example in a private window */ }
}

/** A hash (FNV-1a), so that file names are not kept. */
const key = (fileName) => [...fileName.toUpperCase()].reduce((hash, c) => Math.imul(hash ^ c.codePointAt(0), 16777619) >>> 0, 2166136261).toString(16);

/** ID, name and grade column chosen by hand for a file, or []. */
export const columnsFor = (fileName) => settings.columns[key(fileName)] ?? [];
export const setColumnsFor = (fileName, columns) => change("columns", { ...settings.columns, [key(fileName)]: columns });
