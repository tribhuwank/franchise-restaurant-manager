import { test } from 'node:test';
import assert from 'node:assert/strict';
import { barFor, canSee, moreFor, rolesToGive, screenAt, SCREENS, type Place, type ScreenKey } from './nav.ts';

const ROLES = ['Manager', 'Cashier', 'Cook', 'Rider', 'Owner', 'HeadOffice', 'FrontDesk', 'TableManager'];
const PLACES: Place[] = [undefined, {}, { hotel: true }, { hotel: true, hotelOnly: true }];

test('the bottom bar never has more than four screens plus More', () => {
  for (const p of PLACES) for (const r of ROLES) assert.ok(barFor(r, p).length <= 4, r);
});

test('every screen on the bar or in More is one the role may use, and none is lost', () => {
  for (const p of PLACES) for (const r of ROLES) {
    for (const k of [...barFor(r, p), ...moreFor(r, p)]) assert.ok(canSee(r, k, p), `${r} ${k}`);
    const all = (Object.keys(SCREENS) as ScreenKey[]).filter(k => canSee(r, k, p));
    assert.deepEqual([...barFor(r, p), ...moreFor(r, p)].sort(), all.sort(), r);
  }
});

test('riders and cooks only get their own work', () => {
  assert.deepEqual(barFor('Rider'), ['deliveries', 'rota']);
  assert.ok(!canSee('Cook', 'index'));
  assert.ok(!canSee('Rider', 'kitchen'));
});

test('the table manager gets the tables and their shifts, not the till or the orders list', () => {
  assert.deepEqual([...barFor('TableManager'), ...moreFor('TableManager')], ['tables', 'rota']);
});

test('a manager gives out the jobs the outlet has, and never their own', () => {
  assert.deepEqual(rolesToGive({}), ['TableManager', 'Cashier', 'Cook', 'Rider']);
  assert.ok(rolesToGive({ hotel: true }).includes('FrontDesk'));
  assert.deepEqual(rolesToGive({ hotel: true, hotelOnly: true }), ['FrontDesk', 'Cashier']);
});

test('only an outlet with rooms has the hotel screen', () => {
  assert.ok(!moreFor('Cashier', {}).includes('hotel'));
  assert.ok(moreFor('Cashier', { hotel: true }).includes('hotel'));
});

test('the front desk gets the hotel, their shifts and the printer, and nothing of the restaurant', () => {
  for (const p of PLACES) assert.deepEqual([...barFor('FrontDesk', p), ...moreFor('FrontDesk', p)], ['hotel', 'rota', 'printer']);
});

test('a hotel without a restaurant shows nobody the restaurant screens', () => {
  const only = { hotel: true, hotelOnly: true };
  assert.deepEqual(barFor('Manager', only), ['hotel', 'rota', 'staff', 'printer']);
  assert.deepEqual(barFor('Cashier', only), ['hotel', 'rota', 'printer']);
  assert.deepEqual(barFor('Cook', only), ['rota']);
  for (const r of ROLES) assert.deepEqual(moreFor(r, only), [], r);
});

const NONE = ['Stock', 'Online', 'Staff', 'Accounts', 'Regulars', 'Hotel', 'Franchise'];

test('with only the outlet core nobody sees a screen that was not bought, and everybody lands somewhere', () => {
  for (const p of [{ off: NONE }, { hotel: true, off: ['Staff'] }, { hotel: true, hotelOnly: true, off: ['Staff', 'Online', 'Stock'] }]) for (const r of ROLES) {
    const all = [...barFor(r, p), ...moreFor(r, p)];
    assert.ok(barFor(r, p).length >= 1 && barFor(r, p).length <= 4, r);
    if (p.off.includes('Online')) assert.ok(!all.includes('deliveries'), r);
    if (p.off.includes('Stock')) assert.ok(!all.includes('stock'), r);
  }
  assert.deepEqual(barFor('Cashier', { off: NONE }), ['index', 'tables', 'orders']);
  assert.deepEqual(barFor('Rider', { off: NONE }), ['rota']);
  assert.ok(!rolesToGive({ off: NONE }).includes('Rider'));
});

test('without the staff part the shifts screen is only the checklists', () => {
  assert.equal(screenAt('rota', { off: ['Staff'] }).title, 'Checklists');
  assert.equal(screenAt('rota', {}).title, 'Rota');
});
