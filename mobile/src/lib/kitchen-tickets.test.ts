import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash, createHmac, randomBytes } from 'node:crypto';
import { addAction, cards, hex, hmacSha256, sha256, utf8, keepTickets, readTicket, signTicket, undoAction, type LocalTicket } from './kitchen-tickets.ts';

test('sha256 and hmac match the standard ones', () => {
  for (const s of ['', 'abc', 'x'.repeat(55), 'y'.repeat(64), 'मोमो ×2 '.repeat(40)]) {
    assert.equal(hex(sha256(utf8(s))), createHash('sha256').update(s).digest('hex'));
    const key = randomBytes(32);
    assert.equal(hex(hmacSha256(key, utf8(s))), createHmac('sha256', key).update(s).digest('hex'));
  }
  const long = randomBytes(100);
  assert.equal(hex(hmacSha256(long, utf8('m'))), createHmac('sha256', long).update('m').digest('hex'));
});

const key = randomBytes(32).toString('base64');
const now = Date.parse('2026-12-13T10:00:00Z');
const ticket: LocalTicket = { clientOrderId: '3f2b6c1e-0000-4000-8000-000000000001', outletId: 1, code: '3F2B', type: 'DineIn', label: 'T4',
  lines: [{ name: 'Chicken momo', quantity: 2 }], placedAt: '2026-12-13T09:55:00Z' };

test('the kitchen takes only tickets signed with its outlet key', () => {
  const line = signTicket(ticket, key).trim();
  assert.deepEqual(readTicket(line, key, 1, now), { ticket });
  assert.deepEqual(readTicket(line, randomBytes(32).toString('base64'), 1, now), { error: 'wrong key' });
  const tampered = JSON.parse(line); tampered.t = tampered.t.replace('"quantity":2', '"quantity":20');
  assert.deepEqual(readTicket(JSON.stringify(tampered), key, 1, now), { error: 'wrong key' });
  assert.deepEqual(readTicket(signTicket({ ...ticket, outletId: 2 }, key).trim(), key, 1, now), { error: 'another outlet' });
  assert.deepEqual(readTicket(signTicket({ ...ticket, placedAt: '2026-12-12T09:00:00Z' }, key).trim(), key, 1, now), { error: 'too old' });
  assert.deepEqual(readTicket('hello', key, 1, now), { error: 'not a ticket' });
});

test('local tickets give way to the server order, and cooks\' offline taps move tickets on', () => {
  const order = { id: 7, clientOrderId: ticket.clientOrderId.toUpperCase(), status: 'New', createdAt: '2026-12-13T09:56:00Z' } as never;
  const other = { id: 8, clientOrderId: null, status: 'Preparing', createdAt: '2026-12-13T09:50:00Z' } as never;
  let shown = cards([other], [ticket], []);
  assert.deepEqual(shown.map(c => [c.key, c.status, c.local]), [['o8', 'Preparing', false], [`t${ticket.clientOrderId}`, 'New', true]]);

  let taps = addAction([], { clientOrderId: ticket.clientOrderId, status: 'Preparing', at: '2026-12-13T09:57:00Z' });
  taps = addAction(taps, { clientOrderId: ticket.clientOrderId, status: 'Ready', at: '2026-12-13T09:59:00Z' });
  taps = addAction(taps, { orderId: 8, status: 'Served', at: '2026-12-13T09:59:30Z' });
  assert.equal(taps.length, 2);
  shown = cards([other], [ticket], taps);
  assert.deepEqual(shown.map(c => [c.status, c.pending]), [['Ready', true]]);

  // The till's order reaches the server: one card, still Ready from the tap until the server has it.
  shown = cards([order], [ticket], taps);
  assert.deepEqual(shown.map(c => [c.key, c.status]), [['o7', 'Ready']]);
  assert.deepEqual(keepTickets([ticket], [order], now), []);
  assert.deepEqual(keepTickets([ticket], [], now + 13 * 3600_000), []);
});

test('a wrong tap that is still waiting is taken back one step, never behind the server', () => {
  const order = { id: 9, clientOrderId: null, status: 'Preparing', createdAt: '2026-12-13T09:50:00Z' } as never;
  const at = '2026-12-13T10:00:00Z';
  let taps = addAction([], { orderId: 9, status: 'Ready', at });
  taps = addAction(taps, { orderId: 3, status: 'Ready', at });
  // Two taps offline, Ready then Served: one step back leaves it at Ready.
  const served = { ...cards([order], [], taps)[0], status: 'Served' as const };
  const ready = undoAction(addAction(taps, { orderId: 9, status: 'Served', at }), served, at);
  assert.deepEqual(ready, [{ orderId: 3, status: 'Ready', at }, { orderId: 9, status: 'Ready', at }]);
  // Back again: the server is at Preparing, so nothing is left to send for it.
  assert.deepEqual(undoAction(ready, cards([order], [], ready)[0], at), [{ orderId: 3, status: 'Ready', at }]);
  // A Wi-Fi ticket the server hasn't got goes back to New the same way.
  const local = addAction([], { clientOrderId: ticket.clientOrderId, status: 'Preparing', at });
  assert.deepEqual(undoAction(local, cards([], [ticket], local)[0], at), []);
});
