// Speech recognition with Cohere Transcribe 2.0 Nano and ONNX Runtime Web.
// The order of the steps follows Earshot's asr.ts (see LICENSE-Earshot.txt), without its features for long recordings.
import * as ort from "../ort/ort.webgpu.min.mjs";
import { logMel, SAMPLE_RATE } from "./features.js";
import { Tokenizer } from "./tokenizer.js";
import { encoderFor, fetchModel } from "./model.js";

const START = 13764, END = 3;
const LAYERS_AT_MOST = 32; // only for naming outputs

if (self.crossOriginIsolated) ort.env.wasm.numThreads = Math.min(8, Math.ceil(navigator.hardwareConcurrency / 2));
ort.env.wasm.wasmPaths = new URL("../ort/", import.meta.url).href;

export class Recogniser {
  /** @param device "gpu" or "cpu" */
  static async load(device, source, onProgress) {
    const here = (file) => new URL(file, import.meta.url).href;
    const [filters, tokenizer, files] = await Promise.all([
      fetch(here("mel_filters.bin")).then((r) => r.arrayBuffer()),
      Tokenizer.load(here("tokenizer.json")),
      fetchModel(device, source, onProgress),
    ]);
    const open = (name, onGpu) => ort.InferenceSession.create(files[name], {
      externalData: [{ path: name + ".data", data: files[name + ".data"] }],
      executionProviders: [device === "gpu" ? "webgpu" : "wasm"],
      logSeverityLevel: 3,
      ...(device === "gpu" && { preferredOutputLocation: Object.fromEntries(onGpu.map((output) => [output, "gpu-buffer"])) }),
    });
    const r = new Recogniser();
    r.filters = new Float32Array(filters);
    r.tokenizer = tokenizer;
    // One after the other: two sessions being created at once fail on a graphics card
    r.encoder = await open(encoderFor(device), ["cross_k", "cross_v"]);
    r.decoder = await open("decoder.onnx", [...Array(LAYERS_AT_MOST).keys()].flatMap((i) => [`present_k_${i}`, `present_v_${i}`]));
    await r.transcribe(new Float32Array(SAMPLE_RATE), "en"); // the first run is slow
    return r;
  }

  /** @param samples Mono audio at 16 kHz, at most half a minute. @param language "el" or "en" */
  async transcribe(samples, language) {
    const { data, frames } = logMel(samples, this.filters);
    const { cross_k, cross_v } = await this.encoder.run({ features: new ort.Tensor("float32", data, [1, frames, 128]) }, ["cross_k", "cross_v"]);

    const [, heads, , size] = this.decoder.inputMetadata.find((input) => input.name === "past_k_0").shape;
    let memory = Object.fromEntries([...Array(cross_k.dims[0]).keys()].flatMap((i) =>
      ["k", "v"].map((part) => [`past_${part}_${i}`, new ort.Tensor("float32", new Float32Array(0), [1, heads, 0, size])])));

    let next = [START, ...["startofcontext", "startoftranscript", "pnc", "verbatim", language].map((t) => this.tokenizer.id(`<|${t}|>`))];
    let length = 0;
    const words = [];
    const longest = 24 + 12 * (samples.length / SAMPLE_RATE); // nobody speaks faster; stops endless repetition
    try {
      while (words.length < longest) {
        length += next.length;
        const result = await this.decoder.run({
          input_ids: new ort.Tensor("int64", BigInt64Array.from(next, BigInt), [1, next.length]),
          seqlens_k: new ort.Tensor("int32", Int32Array.of(length - 1), [1]),
          total_seq_len: new ort.Tensor("int32", Int32Array.of(length), []),
          cross_k, cross_v, ...memory,
        });
        Object.values(memory).forEach((tensor) => tensor.dispose());
        memory = Object.fromEntries(Object.keys(memory).map((name) => [name, result[name.replace("past", "present")]]));
        const scores = result.logits.data;
        let best = 0;
        for (let i = 1; i < scores.length; i++) if (scores[i] > scores[best]) best = i;
        if (best === END) break;
        words.push(best);
        next = [best];
      }
    } finally {
      [cross_k, cross_v, ...Object.values(memory)].forEach((tensor) => tensor.dispose());
    }
    return this.tokenizer.decode(words).trim();
  }
}
