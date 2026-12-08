// Test page of the voice guide (/voice-test): stands in for the headset until the Unity client exists.
// Speaks the protocol of server/voice/endpoint.ts: PCM16 at 24 kHz both ways, JSON messages as text frames.

import './page.css';
import workletUrl from './capture-worklet.ts?worker&url';
import { Player } from './player.ts';

type ServerMessage =
  | { type: 'ready'; tier: 'light' | 'boost'; sampleRate: number }
  | { type: 'transcript'; final: boolean; text: string }
  | { type: 'guide_text'; text: string }
  | { type: 'action'; tool: string }
  | { type: 'thinking'; phrase: string }
  | { type: 'speaking'; speaking: boolean }
  | { type: 'interrupted' }
  | { type: 'done' }
  | { type: 'error'; message: string };

/** Key under which the museum keeps its visit code (src/live/visit.ts). */
const VISIT_KEY = 'musee.visit';
const CLOSE_REASONS: Record<number, string> = {
  4403: "Le guide vocal n'est pas activé sur ce serveur.",
  4404: 'Visite inconnue ou expirée.',
  4408: 'Session fermée (inactivité ou durée maximale).',
  4409: 'Une session vocale est déjà ouverte pour cette visite.',
  4429: 'Trop de sessions vocales depuis cette adresse.',
  1009: 'Message audio trop gros.',
  1011: 'Le moteur vocal ne répond plus.',
};

const $ = <T extends Element>(selector: string) => document.querySelector<T>(selector)!;
const form = $<HTMLFormElement>('.voice__connect');
const codeInput = form.elements.namedItem('code') as HTMLInputElement;
const controls = $<HTMLElement>('.voice__controls');
const talk = $<HTMLButtonElement>('[data-talk]');
const micNote = $<HTMLElement>('[data-mic]');
const mute = $<HTMLInputElement>('[data-mute]');
const status = $<HTMLElement>('.voice__status');
const log = $<HTMLOListElement>('.voice__log');

let socket: WebSocket | null = null;
let player: Player | null = null;
let tier: 'light' | 'boost' = 'light';
/** Push-to-talk: the microphone frames are sent only while the button is held. */
let talking = false;
let partial: HTMLLIElement | null = null;
let guideLine: HTMLLIElement | null = null;

codeInput.value = localStorage.getItem(VISIT_KEY) ?? '';

function line(text: string, className = ''): HTMLLIElement {
  const item = document.createElement('li');
  item.textContent = text;
  if (className) item.className = className;
  log.append(item);
  item.scrollIntoView({ block: 'nearest' });
  return item;
}

$<HTMLButtonElement>('[data-new]').addEventListener('click', async () => {
  const response = await fetch('/api/visits', { method: 'POST' });
  const { code } = (await response.json()) as { code: string };
  codeInput.value = code;
});

async function startMicrophone(): Promise<void> {
  const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, channelCount: 1 } });
  const context = new AudioContext();
  await context.audioWorklet.addModule(workletUrl);
  const node = new AudioWorkletNode(context, 'capture-24k');
  node.port.onmessage = (event: MessageEvent<Int16Array>) => {
    if (socket?.readyState !== WebSocket.OPEN || mute.checked) return;
    if (tier === 'boost' || talking) socket.send(event.data.buffer as ArrayBuffer);
  };
  context.createMediaStreamSource(stream).connect(node);
}

function handle(message: ServerMessage): void {
  switch (message.type) {
    case 'ready':
      tier = message.tier;
      controls.hidden = false;
      talk.hidden = tier === 'boost';
      micNote.hidden = tier !== 'boost';
      status.textContent = `Connecté (niveau ${tier === 'boost' ? 'Boost' : 'Light'}).`;
      break;
    case 'transcript':
      partial ??= line('', 'you');
      partial.textContent = `Vous : ${message.text}`;
      if (message.final) {
        partial = null;
        guideLine = null;
      }
      break;
    case 'guide_text':
      guideLine ??= line('Guide : ');
      guideLine.textContent += message.text;
      break;
    case 'thinking':
      line(message.phrase, 'thinking');
      break;
    case 'action': {
      const item = line('');
      const badge = document.createElement('span');
      badge.className = 'action';
      badge.textContent = message.tool;
      item.append(badge);
      break;
    }
    case 'speaking':
      break; // the audio already received keeps playing
    case 'interrupted':
      player?.stop();
      break;
    case 'done':
      guideLine = null;
      break;
    case 'error':
      line(message.message, 'error');
      break;
  }
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const code = codeInput.value.trim();
  if (!code) return;
  socket?.close();
  player ??= new Player();
  await player.resume();
  try {
    await startMicrophone();
  } catch {
    status.textContent = "Micro refusé : autorisez l'accès au micro pour parler au guide.";
    return;
  }
  const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
  socket = new WebSocket(`${scheme}://${location.host}/api/visits/${encodeURIComponent(code)}/voice`);
  socket.binaryType = 'arraybuffer';
  status.textContent = 'Connexion…';
  socket.onmessage = (event: MessageEvent<ArrayBuffer | string>) => {
    if (typeof event.data === 'string') handle(JSON.parse(event.data) as ServerMessage);
    else player?.play(new Int16Array(event.data));
  };
  socket.onclose = (event) => {
    controls.hidden = true;
    status.textContent = CLOSE_REASONS[event.code] ?? 'Déconnecté.';
  };
});

function press(down: boolean): void {
  if (tier !== 'light' || talking === down || socket?.readyState !== WebSocket.OPEN) return;
  talking = down;
  talk.setAttribute('aria-pressed', String(down));
  if (down) player?.stop();
  socket.send(JSON.stringify({ type: down ? 'start' : 'stop' }));
}

talk.addEventListener('pointerdown', () => press(true));
talk.addEventListener('pointerup', () => press(false));
talk.addEventListener('pointerleave', () => press(false));
document.addEventListener('keydown', (event) => {
  if (event.code === 'Space' && !event.repeat && document.activeElement?.tagName !== 'INPUT') {
    event.preventDefault();
    press(true);
  }
});
document.addEventListener('keyup', (event) => {
  if (event.code === 'Space') press(false);
});
mute.addEventListener('change', () => socket?.send(JSON.stringify({ type: 'mute', muted: mute.checked })));
