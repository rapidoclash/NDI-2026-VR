// Splits the guide's streamed text into sentences, so that each one is spoken as soon as it is complete.
// A boundary is ., !, ? or … followed by a space and a character that does not continue the sentence (not a
// lowercase letter). Pieces shorter than MIN_CHARS ("Oui.", "M.") are joined to the next one.

const MIN_CHARS = 25;
const BOUNDARY = /[.!?…]+\s+(?=\S)/g;

export class SentenceSplitter {
  private buffer = '';
  private pending = '';

  push(text: string): string[] {
    this.buffer += text;
    const out: string[] = [];
    let start = 0;
    BOUNDARY.lastIndex = 0;
    for (let match = BOUNDARY.exec(this.buffer); match; match = BOUNDARY.exec(this.buffer)) {
      // A lowercase letter after the mark continues the sentence ("Il a dit… peut-être").
      if (/\p{Ll}/u.test(this.buffer[match.index + match[0].length]!)) continue;
      const piece = this.buffer.slice(start, match.index + match[0].trimEnd().length).trim();
      start = match.index + match[0].length;
      this.pending = this.pending ? `${this.pending} ${piece}` : piece;
      if (this.pending.length >= MIN_CHARS) {
        out.push(this.pending);
        this.pending = '';
      }
    }
    this.buffer = this.buffer.slice(start);
    return out;
  }

  flush(): string[] {
    const rest = [this.pending, this.buffer.trim()].filter(Boolean).join(' ');
    this.pending = '';
    this.buffer = '';
    return rest ? [rest] : [];
  }
}
