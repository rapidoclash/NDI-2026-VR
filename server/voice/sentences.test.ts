// Sentence splitting of the guide's streamed text, so that TTS can start before the answer is complete.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { SentenceSplitter } from './sentences.ts';

const all = (pieces: string[]) => {
  const s = new SentenceSplitter();
  return [...pieces.flatMap((p) => s.push(p)), ...s.flush()];
};

test('splits on . ! ? … followed by a space, as the text streams in', () => {
  const s = new SentenceSplitter();
  assert.deepEqual(s.push('Te voilà dans la salle Énergie. Regarde'), ['Te voilà dans la salle Énergie.']);
  assert.deepEqual(s.push(' bien cette vitrine, elle est géniale ! Tu veux'), ['Regarde bien cette vitrine, elle est géniale !']);
  assert.deepEqual(s.push(' en savoir plus sur elle ? Alors… '), ['Tu veux en savoir plus sur elle ?']);
  assert.deepEqual(s.flush(), ['Alors…']);
});

test('joins pieces under 25 characters to the next one', () => {
  assert.deepEqual(all(['Oui. Bien sûr. ', "C'est une très belle invention du siècle. Fin"]), ["Oui. Bien sûr. C'est une très belle invention du siècle.", 'Fin']);
});

test('does not split "M. Dupont", "3.5" or a lowercase continuation', () => {
  assert.deepEqual(all(['Le prix revient à M. Dupont pour son travail sur 3.5 milliards de cellules. Voilà la suite de cette histoire.']), [
    'Le prix revient à M. Dupont pour son travail sur 3.5 milliards de cellules.',
    'Voilà la suite de cette histoire.',
  ]);
  assert.deepEqual(all(['Il a dit… peut-être que oui, mais personne ne le savait encore. Ensuite tout a changé pour eux.']), [
    'Il a dit… peut-être que oui, mais personne ne le savait encore.',
    'Ensuite tout a changé pour eux.',
  ]);
});

test('flush returns the remainder, nothing when empty', () => {
  const s = new SentenceSplitter();
  assert.deepEqual(s.flush(), []);
  s.push('Sans ponctuation finale');
  assert.deepEqual(s.flush(), ['Sans ponctuation finale']);
  assert.deepEqual(s.flush(), []);
});
