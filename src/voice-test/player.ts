// Plays the guide's voice: 16-bit PCM frames at 24 kHz, queued back to back. stop() cuts it at once (barge-in).

const RATE = 24_000;

export class Player {
  private readonly context = new AudioContext({ sampleRate: RATE });
  private next = 0;
  private readonly playing = new Set<AudioBufferSourceNode>();

  play(pcm: Int16Array): void {
    if (pcm.length === 0) return;
    const buffer = this.context.createBuffer(1, pcm.length, RATE);
    const channel = buffer.getChannelData(0);
    for (let i = 0; i < pcm.length; i++) channel[i] = pcm[i]! / 32768;
    const source = this.context.createBufferSource();
    source.buffer = buffer;
    source.connect(this.context.destination);
    this.next = Math.max(this.next, this.context.currentTime + 0.05);
    source.start(this.next);
    this.next += buffer.duration;
    this.playing.add(source);
    source.onended = () => this.playing.delete(source);
  }

  stop(): void {
    for (const source of this.playing) source.stop();
    this.playing.clear();
    this.next = 0;
  }

  resume(): Promise<void> {
    return this.context.resume();
  }
}
