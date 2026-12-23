import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { DYNAMIC_KEYS, ENTRIES, hasKey, translate } from './strings.ts';

const src = join(import.meta.dirname, '..');
const files = ['app', 'components', 'lib'].flatMap(d => readdirSync(join(src, d)).filter(f => f.endsWith('.tsx')).map(f => join(src, d, f)));
const used = new Set<string>(DYNAMIC_KEYS);
for (const f of files) {
  for (const m of readFileSync(f, 'utf8').matchAll(/\bt\((?:'((?:[^'\\]|\\.)*)'|"((?:[^"\\]|\\.)*)")/g)) used.add(m[1] ?? m[2]);
}
const gaps = (s: string) => [...s.matchAll(/\{(\w+)\}/g)].map(m => m[1]).sort().join(',');

test('every text the app shows through t() has Nepali and Hindi', () => {
  assert.ok(used.size > 100, `only found ${used.size} keys; is the scan broken?`);
  assert.deepEqual([...used].filter(k => !hasKey(k)), []);
});

test('translations keep the same {gaps} as the English', () => {
  const bad = Object.entries(ENTRIES).filter(([k, [ne, hi]]) => gaps(ne) !== gaps(k) || gaps(hi) !== gaps(k)).map(([k]) => k);
  assert.deepEqual(bad, []);
});

test('fills gaps and falls back to English', () => {
  assert.equal(translate('ne', 'Table {name}', { name: 'T4' }), 'टेबल T4');
  assert.equal(translate('hi', '{n} guests', { n: 3 }), '3 मेहमान');
  assert.equal(translate('en', 'Table {name}', { name: 'T4' }), 'Table T4');
  assert.equal(translate('ne', 'eSewa'), 'eSewa');
  assert.equal(translate('en', 'TableManager'), 'Table manager');
});
