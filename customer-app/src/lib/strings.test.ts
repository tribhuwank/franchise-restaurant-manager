import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { APP_STRINGS, hasKey, translate } from './strings.ts';

const src = join(import.meta.dirname, '..');
const files = (readdirSync(src, { recursive: true }) as string[]).filter(f => /\.tsx?$/.test(f) && !/test\.ts$|strings\.ts$/.test(f));
const used = new Set<string>();
const text = `'((?:[^'\\\\\\n]|\\\\.)*)'|"((?:[^"\\\\\\n]|\\\\.)*)"`;
for (const f of files) {
  const s = readFileSync(join(src, f), 'utf8');
  for (const m of s.matchAll(new RegExp(`(?<![\\w.])(?:t|tr)\\(\\s*(?:${text})`, 'g'))) used.add(m[1] ?? m[2]);
  // Whole sentences the app hands to t() through a variable: alerts, what stops an order, errors, labels.
  for (const m of s.matchAll(new RegExp(`(?:title: |body: |label: |setPlaceNote\\(|return |\\? |: |new Error\\(|new ApiError\\()(?:${text})`, 'g'))) {
    const v = m[1] ?? m[2];
    if (/^[A-Z{][^/<>]*[ .?!]/.test(v)) used.add(v);
  }
}
for (const k of ['Order received', 'Cooking', 'Packed, waiting for the rider', 'On the way', 'Delivered', 'Ready to collect', 'Collected', 'Delivery', 'Pickup', 'Cash', 'Home', 'Work', 'Other',
  'Received', 'Ready', 'Done', 'Cancelled', 'Top-up', 'Paid', 'Refund', 'Cashback', 'Adjustment', 'Catering', 'Nepal', 'India']) used.add(k);
const gaps = (s: string) => [...s.matchAll(/\{(\w+)\}/g)].map(m => m[1]).sort().join(',');

test('every text in the app has Nepali and Hindi', () => {
  assert.ok(used.size > 100, `only found ${used.size} texts; is the scan broken?`);
  assert.deepEqual([...used].filter(k => !hasKey(k)), []);
});

test('the app\'s own translations keep the same {gaps}, and are all needed', () => {
  assert.deepEqual(Object.entries(APP_STRINGS).filter(([en, r]) => r.some(x => !x || gaps(x) !== gaps(en))).map(([en]) => en), []);
  assert.deepEqual(Object.keys(APP_STRINGS).filter(k => !used.has(k)), []);
});

test('gaps are filled in the chosen language', () => { assert.equal(translate('en', 'Order #{n} is ready', { n: 7 }), 'Order #7 is ready'); });
