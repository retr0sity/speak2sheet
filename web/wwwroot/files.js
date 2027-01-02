// Opening and storing gradebooks. Chrome and Edge can write into the file itself; elsewhere a copy is downloaded.

const formats = {
  "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet": [".xlsx"],
  "application/vnd.ms-excel.sheet.macroEnabled.12": [".xlsm"],
  "application/vnd.ms-excel": [".xls"],
  "application/vnd.oasis.opendocument.spreadsheet": [".ods", ".fods"],
  "text/csv": [".csv"],
  "text/tab-separated-values": [".tsv"],
};

export const canWriteFiles = "showOpenFilePicker" in window;

/** @returns {name, content, handle}, or nothing when the user changed their mind */
export async function pickFile(description) {
  if (!canWriteFiles) {
    const input = Object.assign(document.createElement("input"), { type: "file", accept: Object.values(formats).flat().join() });
    const file = await new Promise((resolve) => {
      input.onchange = () => resolve(input.files[0]);
      input.oncancel = () => resolve();
      input.click();
    });
    return file && read(file);
  }
  try {
    const [handle] = await showOpenFilePicker({ types: [{ description, accept: formats }] });
    return await openHandle(handle);
  } catch (e) {
    if (e.name === "AbortError") return;
    throw e;
  }
}

/** Asks for permission to write at once, because later, while grading by voice, the browser would not ask. */
export async function openHandle(handle) {
  const permission = await handle.requestPermission?.({ mode: "readwrite" }) ?? "granted";
  if (permission !== "granted" && await handle.queryPermission({ mode: "read" }) !== "granted") return;
  return { ...await read(await handle.getFile()), handle: permission === "granted" ? handle : undefined };
}

export const read = async (file) => ({ name: file.name, content: new Uint8Array(await file.arrayBuffer()) });

export async function write(handle, content) {
  const stream = await handle.createWritable(); // replaces the file only when it is closed
  try {
    await stream.write(content);
    await stream.close();
  } catch (e) {
    await stream.abort().catch(() => {});
    throw e;
  }
}

export function download(name, content) {
  const url = URL.createObjectURL(new Blob([content]));
  Object.assign(document.createElement("a"), { href: url, download: name }).click();
  setTimeout(() => URL.revokeObjectURL(url), 60000);
}

/** "grades.xlsx", "other" => "grades.other.xlsx" */
export const variant = (name, word) => name.replace(/(\.\w+)?$/, `.${word}$1`);

// --- Kept in this browser between visits: the last file's handle, and the original of the file saved last ---

const database = new Promise((resolve, reject) => {
  const request = indexedDB.open("speak2sheet", 1);
  request.onupgradeneeded = () => request.result.createObjectStore("files");
  request.onsuccess = () => resolve(request.result);
  request.onerror = () => reject(request.error);
});

async function inStore(mode, action) {
  try {
    const store = (await database).transaction("files", mode, { durability: "strict" }).objectStore("files");
    return await new Promise((resolve, reject) => {
      const request = action(store);
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => reject(request.error);
    });
  } catch (e) {
    console.warn("Not remembered:", e); // for example in a private window
  }
}
export const remember = (key, value) => inStore("readwrite", (store) => store.put(value, key));
export const recall = (key) => inStore("readonly", (store) => store.get(key));
