// The speech model: Cohere Transcribe 2.0 Nano, converted for browsers (Apache License 2.0).
// It is downloaded once, checked, and then kept by the browser.
const SOURCE = "https://huggingface.co/rjwittams/cohere-transcribe-2-nano-onnx-q4/resolve/9cc0018099d977756fb517f2f03c118a7661b661/";
const STORE = "speak2sheet-model-1";

const FILES = {
  "encoder-fp16.onnx": [728663, "6cedf12c12bf5105f14f8ce2c8147cb3b3ea50bd3279c280c15daea279fe8a70"],
  "encoder-fp16.onnx.data": [213176832, "cf98a431871280f6ebd481d92f6f43577186950a5318e548567c0dea9f36152b"],
  "encoder.onnx": [863923, "54c4b2730e5ab9d4aa07fe8fe5f2c12d6119be672cfe2fab8a3dab5e4caff162"],
  "encoder.onnx.data": [237529088, "e16816f27c11cfb0eb1f18ea5b74cf679a46cbea73710607368637e0b7ef63ff"],
  "decoder.onnx": [36711, "f08f34ae80458cd74e5a5eae16947b8eeb0f3a569c5df50ce80955e72d35748e"],
  "decoder.onnx.data": [54906880, "2de24f541f534126dbda64d8d4eb2aa6dac2bcd8f210143736a7383e36d5405e"],
};

/** "gpu" where the graphics card can run the smaller encoder, otherwise "cpu". */
export async function bestDevice() {
  const adapter = await navigator.gpu?.requestAdapter().catch(() => null);
  return adapter?.features.has("shader-f16") ? "gpu" : "cpu";
}

export const encoderFor = (device) => (device === "gpu" ? "encoder-fp16.onnx" : "encoder.onnx");
const filesFor = (device) => [encoderFor(device), "decoder.onnx"].flatMap((name) => [name, name + ".data"]);
const key = (name) => new URL("model/" + name, location.origin).href;

/** Where nothing can be kept, everything is missing every time. */
const openStore = () => caches.open(STORE).catch(() => ({ match: async () => undefined, put: async () => {} }));

/** Bytes that still have to be downloaded. */
export async function missing(device) {
  const store = await openStore();
  const found = await Promise.all(filesFor(device).map((name) => store.match(key(name))));
  return filesFor(device).reduce((sum, name, i) => sum + (found[i] ? 0 : FILES[name][0]), 0);
}

/** All files the device needs, by name. */
export async function fetchModel(device, source = SOURCE, onProgress = () => {}) {
  const store = await openStore();
  const names = filesFor(device);
  const total = await missing(device);
  let received = 0;
  const contents = await Promise.all(names.map(async (name) => {
    const stored = await store.match(key(name));
    if (stored) return new Uint8Array(await stored.arrayBuffer());

    const content = await download(source + name, FILES[name], (bytes) => onProgress((received += bytes) / total));
    // Without room to keep it, it still works until the page is closed
    await store.put(key(name), new Response(content)).catch((e) => console.warn("The model could not be stored:", e));
    return content;
  }));
  return Object.fromEntries(names.map((name, i) => [name, contents[i]]));
}

async function download(url, [size, hash], onBytes) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url}: ${response.status}`);
  const content = new Uint8Array(size);
  let at = 0;
  for (const reader = response.body.getReader(); ;) {
    const { done, value } = await reader.read();
    if (done) break;
    if (at + value.length > size) throw new Error(`${url}: too long`);
    content.set(value, at);
    at += value.length;
    onBytes(value.length);
  }
  const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", content));
  if (digest.toHex?.() !== hash && [...digest].map((b) => b.toString(16).padStart(2, "0")).join("") !== hash)
    throw new Error(`${url}: damaged download`);
  return content;
}
