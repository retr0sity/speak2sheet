// Runs the recogniser beside the page, so that the page never stops responding.
import { Recogniser } from "./recogniser.js";

let recogniser;

onmessage = async ({ data: { id, load, samples, language } }) => {
  try {
    if (load) {
      recogniser = await Recogniser.load(load.device, load.source, (progress) => postMessage({ id, progress }));
      postMessage({ id, result: true });
    } else postMessage({ id, result: await recogniser.transcribe(samples, language) });
  } catch (e) {
    console.error(e);
    postMessage({ id, error: String(e?.message ?? e) });
  }
};
