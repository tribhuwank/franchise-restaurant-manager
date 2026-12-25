import { test } from 'node:test';
import assert from 'node:assert/strict';
import { isOver, newsFor, stageOf } from './news.ts';

const step = (at: string | null) => ({ label: 'x', at });
const order = (status: string, delivery: string | null, done = false) => ({
  status, type: delivery ? 'Delivery' as const : 'Pickup' as const, number: 7, outletName: 'Thamel', steps: [step('t'), step(done ? 't' : null)],
  delivery: delivery ? { status: delivery, riderName: delivery === 'Waiting' ? null : 'Rajan' } : null,
});

test('a delivery goes from placed to delivered, with one alert at each change', () => {
  let stage = stageOf(order('New', 'Waiting'));
  assert.equal(stage, 'placed');
  const titles: string[] = [];
  for (const t of [order('New', 'Assigned'), order('Preparing', 'Assigned'), order('Preparing', 'Assigned'), order('Ready', 'Assigned'), order('Served', 'OnTheWay'), order('Served', 'Delivered', true)]) {
    const n = newsFor(stage, t);
    if (n) titles.push(n.title);
    stage = stageOf(t);
  }
  assert.deepEqual(titles, ['Order #{n} confirmed', 'Order #{n} is on the way', 'Order #{n} delivered']);
  assert.ok(isOver(stage));
});

test('a pickup order says when to collect it, and nothing once collected', () => {
  assert.equal(newsFor('cooking', order('Ready', null))?.title, 'Order #{n} is ready');
  assert.equal(newsFor('ready', order('Served', null, true)), null);
});

test('an order that failed or was cancelled is told and then left alone', () => {
  assert.equal(stageOf(order('Ready', 'Failed')), 'failed');
  assert.ok(newsFor('onway', order('Ready', 'Failed')));
  assert.ok(newsFor('placed', order('Cancelled', 'Failed'))?.title.includes('cancelled'));
  assert.ok(isOver('failed') && isOver('cancelled') && !isOver('ready'));
});
