// Microphone capture in an AudioWorklet: downsamples to 24 kHz and posts 20 ms frames of 16-bit PCM.
// Runs in the audio rendering thread, where `sampleRate`, `registerProcessor` and `AudioWorkletProcessor` exist.

declare const sampleRate: number;
declare function registerProcessor(name: string, processor: new () => unknown): void;
declare class AudioWorkletProcessor {
  readonly port: MessagePort;
}

const TARGET_RATE = 24_000;
const FRAME = 480; // 20 ms at 24 kHz

class CaptureProcessor extends AudioWorkletProcessor {
  private position = 0;
  private frame = new Int16Array(FRAME);
  private filled = 0;

  process(inputs: Float32Array[][]): boolean {
    const input = inputs[0]?.[0];
    if (!input) return true;
    const step = sampleRate / TARGET_RATE;
    // Nearest-sample downsampling, good enough for speech recognition.
    for (; this.position < input.length; this.position += step) {
      const sample = Math.max(-1, Math.min(1, input[Math.floor(this.position)]!));
      this.frame[this.filled++] = Math.round(sample * 32767);
      if (this.filled === FRAME) {
        this.port.postMessage(this.frame, [this.frame.buffer]);
        this.frame = new Int16Array(FRAME);
        this.filled = 0;
      }
    }
    this.position -= input.length;
    return true;
  }
}

registerProcessor('capture-24k', CaptureProcessor);
