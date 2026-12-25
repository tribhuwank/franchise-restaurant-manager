import { test } from 'node:test';
import assert from 'node:assert/strict';
import { attemptFor, missing, rupees } from './checkout.ts';
import type { OrderBody } from './api.ts';

const body: OrderBody = { type: 'Delivery', lines: [{ menuItemId: 1, quantity: 2 }], name: 'Gita', phone: '9841234567', paymentMethod: 'Cash', tip: 0, zoneId: 1, address: 'Thamel 5', note: null, latitude: null, longitude: null };
let n = 0;
const id = () => `id-${++n}`;

test('trying the same order again keeps its id, a changed order gets a new one', () => {
  const first = attemptFor(null, body, id);
  assert.equal(attemptFor(first, { ...body }, id).id, first.id);
  assert.notEqual(attemptFor(first, { ...body, lines: [{ menuItemId: 1, quantity: 3 }] }, id).id, first.id);
});

test('an order needs an area and address only when it is delivered', () => {
  const base = { open: true, count: 1, delivery: true, zoneId: null, needsPin: false, pinned: false, quote: null, contact: { name: 'Gita', phone: '98412 34567', address: '', note: '' } };
  assert.equal(missing(base), 'Choose where we should deliver.');
  assert.equal(missing({ ...base, zoneId: 1 }), 'Enter your delivery address.');
  assert.equal(missing({ ...base, delivery: false }), null);
  assert.equal(missing({ ...base, open: false })?.startsWith("This restaurant isn't"), true);
  assert.equal(missing({ ...base, delivery: false, contact: { ...base.contact, phone: '12345' } }), 'Enter your mobile number.');
});

test('where the restaurant needs a spot on the map, a delivery waits for one and a pickup does not', () => {
  const o = { open: true, count: 1, delivery: true, zoneId: 1, needsPin: true, pinned: false, quote: null, contact: { name: 'Gita', phone: '9841234567', address: 'Thamel 5', note: '' } };
  assert.equal(missing(o), 'Mark where we should deliver on the map, or share your location.');
  assert.equal(missing({ ...o, pinned: true }), null);
  assert.equal(missing({ ...o, delivery: false }), null);
  assert.equal(missing({ ...o, needsPin: false }), null);
});

test("the server's reason for refusing a delivery is shown, but not for pickup", () => {
  const quote = { items: 1, deliveryFee: 0, subtotal: 1, tax: 0, total: 1, currency: 'NPR', problem: 'Too small.', zoneId: 1, km: null };
  const o = { open: true, count: 1, delivery: true, zoneId: 1, needsPin: false, pinned: false, quote, contact: { name: 'Gita', phone: '9841234567', address: 'Thamel 5', note: '' } };
  assert.equal(missing(o), 'Too small.');
  assert.equal(missing({ ...o, delivery: false }), null);
});

test('money reads the way people write it', () => { assert.equal(rupees(125000, 'NPR'), 'Rs 1,25,000'); assert.equal(rupees(99.5, 'INR'), '₹ 99.5'); });
