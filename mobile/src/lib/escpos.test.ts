import { test } from 'node:test';
import assert from 'node:assert/strict';
import { chunks, encode, toBase64, toPrintable } from './escpos.ts';

test('rupee sign and other symbols become plain text the printer knows', () => {
  assert.equal(toPrintable('Total ₹ 714 – paid'), 'Total Rs 714 - paid');
  assert.equal(toPrintable('मोमो x2\r\n'), '???? x2\n');
});

test('80 mm uses font A, 58 mm font B, then text, feed and cut', () => {
  const a = encode({ text: 'Hi\n', paper: 80 });
  assert.deepEqual([...a.slice(0, 10)], [0x1b, 0x40, 0x1b, 0x74, 0, 0x1b, 0x4d, 0, 0x1b, 0x61]);
  assert.deepEqual([...a.slice(11, 14)], [72, 105, 10]);
  assert.deepEqual([...a.slice(-7)], [0x1b, 0x64, 4, 0x1d, 0x56, 66, 0]);
  assert.equal(encode({ text: 'Hi', paper: 58 })[7], 1);
});

test('cash drawer kick comes after the cut, and cutting can be turned off', () => {
  const d = encode({ text: 'x', paper: 80, openDrawer: true });
  assert.deepEqual([...d.slice(-5)], [0x1b, 0x70, 0, 25, 250]);
  const n = encode({ text: 'x', paper: 80, cut: false });
  assert.deepEqual([...n.slice(-3)], [0x1b, 0x64, 4]);
});

test('base64 matches the standard encoder, and chunks cover every byte', () => {
  for (const s of ['', 'a', 'ab', 'abc', 'Receipt #1042\n']) {
    const bytes = new TextEncoder().encode(s);
    assert.equal(toBase64(bytes), Buffer.from(bytes).toString('base64'));
  }
  const data = Uint8Array.from({ length: 450 }, (_, i) => i % 256);
  const parts = chunks(data, 180);
  assert.deepEqual(parts.map(p => p.length), [180, 180, 90]);
});

test('a QR code is stored with its length, printed centred, and left out when there is none', () => {
  const value = 'x'.repeat(300);
  const d = [...encode({ text: 'a', paper: 80, qr: value })];
  const at = d.findIndex((_, i) => d.slice(i, i + 8).join() === [0x1d, 0x28, 0x6b, 303 & 255, 303 >> 8, 49, 80, 48].join());
  assert.ok(at > 0);
  assert.equal(String.fromCharCode(...d.slice(at + 8, at + 308)), value);
  assert.deepEqual(d.slice(at + 308, at + 316), [0x1d, 0x28, 0x6b, 3, 0, 49, 81, 48]);
  assert.equal([...encode({ text: 'a', paper: 80 })].includes(0x28), false);
});
