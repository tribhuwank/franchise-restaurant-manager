import { test } from 'node:test';
import assert from 'node:assert/strict';
import { barFor, canSee, moreFor, SCREENS, type ScreenKey } from './nav.ts';

const ROLES = ['Manager', 'Cashier', 'Cook', 'Rider', 'Owner', 'HeadOffice'];

test('the bottom bar never has more than four screens plus More', () => {
  for (const r of ROLES) assert.ok(barFor(r).length <= 4, r);
});

test('every screen on the bar or in More is one the role may use, and none is lost', () => {
  for (const r of ROLES) {
    for (const k of [...barFor(r), ...moreFor(r)]) assert.ok(canSee(r, k), `${r} ${k}`);
    const all = (Object.keys(SCREENS) as ScreenKey[]).filter(k => canSee(r, k));
    assert.deepEqual([...barFor(r), ...moreFor(r)].sort(), all.sort(), r);
  }
});

test('riders and cooks only get their own work', () => {
  assert.deepEqual(barFor('Rider'), ['deliveries', 'rota']);
  assert.ok(!canSee('Cook', 'index'));
  assert.ok(!canSee('Rider', 'kitchen'));
});
