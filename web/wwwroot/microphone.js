// The microphone as 32-bit floats at 16 kHz.
const RATE = 16000;

export class Microphone {
  #context; #stream; #starting = 0;

  get isRunning() { return Boolean(this.#stream); }

  /** @param onSamples called with every tenth of a second @param onLost called when the microphone was unplugged */
  async start(onSamples, onLost) {
    this.stop();
    const attempt = this.#starting;
    // The signal as it is, like the app gets it: the model copes with noise better than with what these make of it
    const stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: false, noiseSuppression: false, autoGainControl: false } });
    if (attempt !== this.#starting) return stream.getTracks().forEach((track) => track.stop()); // stopped meanwhile
    this.#stream = stream;
    stream.getAudioTracks()[0].addEventListener("ended", onLost);

    let source;
    try {
      this.#context = new AudioContext({ sampleRate: RATE });
      source = this.#context.createMediaStreamSource(stream);
    } catch { // some browsers only record at the microphone's own rate; the worklet then converts it
      this.#context?.close();
      this.#context = new AudioContext();
      source = this.#context.createMediaStreamSource(stream);
    }
    const context = this.#context;
    try {
      await context.audioWorklet.addModule(new URL("microphone-worklet.js", import.meta.url));
    } catch (e) {
      if (context === this.#context) throw e; // otherwise it was stopped meanwhile
    }
    if (context !== this.#context) return;
    const feed = new AudioWorkletNode(context, "microphone", { numberOfOutputs: 0, processorOptions: { rate: RATE } });
    feed.port.onmessage = ({ data }) => { if (context === this.#context) onSamples(data); };
    source.connect(feed);
    await context.resume();
  }

  stop() {
    this.#starting++;
    this.#stream?.getTracks().forEach((track) => track.stop());
    this.#context?.close();
    this.#stream = this.#context = undefined;
  }
}
