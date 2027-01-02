// What is kept in this browser about the open gradebook, in case the computer turns off or the browser closes the page.
import { recall, remember } from "./files.js";

// Another tab may be open as well. Only the first one keeps something, so that they never mix up their gradebooks.
const isFirstTab = await new Promise((resolve) => {
  if (!navigator.locks) return resolve(true);
  navigator.locks.request("speak2sheet", { signal: AbortSignal.timeout(1000) }, () => {
    resolve(true);
    return new Promise(() => {}); // held until the page is gone
  }).catch(() => resolve(false));
});

// Stays behind only if the page had no time to say goodbye
const flag = (isOpen) => {
  try {
    const before = localStorage.getItem("open");
    if (isOpen) localStorage.setItem("open", "yes");
    else localStorage.removeItem("open");
    return Boolean(before);
  } catch { /* not kept, for example in a private window */ }
};

/** @param record { name, handle, content, stored, isUnsaved, grades, others, graded, students, last } */
export function keep(record) {
  if (!isFirstTab) return;
  flag(true);
  remember("open", record);
}

/** What was open when the page ended suddenly or with unsaved changes, or nothing. Also says which of the two. */
export async function leftOver() {
  if (!isFirstTab) return;
  const wasSudden = flag(false), record = await recall("open");
  if (record && (wasSudden || record.isUnsaved)) return { ...record, wasSudden };
  if (record) forget();
}

export const forget = () => remember("open", undefined);

/** The page closes as it should. */
export const sayGoodbye = () => { if (isFirstTab) flag(false); };
