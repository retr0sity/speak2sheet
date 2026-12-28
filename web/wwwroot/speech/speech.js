// The page's side of speech recognition.
import { bestDevice, missing } from "./model.js";

const SLOW = 1; // seconds; then a wrong guess costs more than a right one saves

export class Speech {
  #worker; #waiting = new Map(); #count = 0; #seconds = 0;
  isReady = false;
  /** Whether the user has to agree to a download, or try again. */
  isNeeded = false;

  /** Finds out what is still missing on this computer. */
  async prepare() {
    this.device = await bestDevice();
    this.missingBytes = await missing(this.device);
    this.isNeeded = this.missingBytes > 0;
  }

  async load(onProgress) {
    this.isNeeded = false;
    try {
      navigator.storage?.persist?.().catch(() => {}); // asks the browser not to throw the model away
      this.#worker = new Worker(new URL("worker.js", import.meta.url), { type: "module" });
      this.#worker.onmessage = ({ data }) => this.#onAnswer(data);
      this.#worker.onerror = (event) => this.#fail(new Error(event.message));
      // For trying the site without the internet: files in dist/model
      const isLocal = location.hostname === "localhost" && new URLSearchParams(location.search).has("local");
      await this.#ask({ load: { device: this.device, source: isLocal ? new URL("model/", location.href).href : undefined } }, onProgress);
      this.isReady = true;
    } catch (e) {
      this.isNeeded = true;
      this.#worker?.terminate();
      throw e;
    }
  }

  get isFast() { return this.isReady && this.#seconds < SLOW; }

  async transcribe(samples, language) {
    const start = performance.now();
    const transcript = await this.#ask({ samples, language });
    this.#seconds = (performance.now() - start) / 1000;
    return transcript;
  }

  #ask(question, onProgress) {
    return new Promise((resolve, reject) => {
      this.#waiting.set(++this.#count, { resolve, reject, onProgress });
      this.#worker.postMessage({ id: this.#count, ...question });
    });
  }

  #onAnswer({ id, progress, result, error }) {
    const question = this.#waiting.get(id);
    if (!question) return;
    if (progress !== undefined) return question.onProgress?.(progress);
    this.#waiting.delete(id);
    if (error) question.reject(new Error(error));
    else question.resolve(result);
  }

  #fail(error) {
    for (const { reject } of this.#waiting.values()) reject(error);
    this.#waiting.clear();
  }
}
