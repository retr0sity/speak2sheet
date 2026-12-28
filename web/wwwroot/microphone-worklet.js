// Collects the signal, converts it to the wanted rate if necessary, and hands it to the page.
registerProcessor("microphone", class extends AudioWorkletProcessor {
  constructor({ processorOptions: { rate } }) {
    super();
    this.step = sampleRate / rate; // input samples per output sample
    this.block = new Float32Array(rate / 10);
    this.filled = 0;
    this.sum = this.weight = 0;
  }

  process([[samples]]) {
    if (samples) for (const sample of samples) this.add(sample);
    return true;
  }

  // Every output sample is the average of the stretch of input it stands for
  add(sample) {
    let left = 1;
    while (this.weight + left >= this.step - 1e-9) {
      const part = this.step - this.weight;
      this.block[this.filled++] = (this.sum + sample * part) / this.step;
      left -= part;
      this.sum = this.weight = 0;
      if (this.filled === this.block.length) {
        this.port.postMessage(this.block);
        this.filled = 0;
      }
    }
    this.sum += sample * left;
    this.weight += left;
  }
});
