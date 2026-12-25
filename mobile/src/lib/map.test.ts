import { test } from 'node:test';
import assert from 'node:assert/strict';
import { awayFrom, directionsUrl, fit, roadKm, tilesFor, toPixels, toPoint } from './map.ts';

const thamel = { lat: 27.7154, lng: 85.3123 }, patan = { lat: 27.6766, lng: 85.3240 };

test('a point goes to pixels and back', () => {
  const p = toPixels(thamel, 15), q = toPoint(p.x, p.y, 15);
  assert.ok(Math.abs(q.lat - thamel.lat) < 1e-6 && Math.abs(q.lng - thamel.lng) < 1e-6);
  // The tile OpenStreetMap serves for this spot.
  assert.deepEqual([Math.floor(p.x / 256), Math.floor(p.y / 256)], [24149, 13756]);
});

test('the view shows both the rider and the customer', () => {
  const v = fit([thamel, patan], 360, 260)!;
  const c = toPixels(v.center, v.zoom);
  for (const p of [thamel, patan].map(x => toPixels(x, v.zoom))) assert.ok(Math.abs(p.x - c.x) <= 180 - 39 && Math.abs(p.y - c.y) <= 130 - 39);
  assert.equal(fit([thamel], 360, 260)!.zoom, 16);
  assert.equal(fit([], 360, 260), null);
});

test('the tiles cover the whole view', () => {
  const tiles = tilesFor(fit([thamel, patan], 360, 260)!, 360, 260);
  assert.ok(Math.min(...tiles.map(t => t.left)) <= 0 && Math.max(...tiles.map(t => t.left + 256)) >= 360);
  assert.ok(Math.min(...tiles.map(t => t.top)) <= 0 && Math.max(...tiles.map(t => t.top + 256)) >= 260);
});

test('distance is about right', () => { const km = roadKm(thamel, patan); assert.ok(km > 6 && km < 6.4, String(km)); });

test('directions go to the pin, or to the written address in the outlet\'s city', () => {
  assert.match(directionsUrl({ latitude: 27.7, longitude: 85.3, address: 'x' }, 'Kathmandu'), /destination=27\.7%2C85\.3&/);
  assert.match(directionsUrl({ latitude: null, longitude: null, address: 'House 4 & 5, Thamel' }, 'Kathmandu'), /destination=House%204%20%26%205%2C%20Thamel%2C%20Kathmandu&/);
  assert.match(directionsUrl({ latitude: null, longitude: null, address: 'Thamel, kathmandu' }, 'Kathmandu'), /destination=Thamel%2C%20kathmandu&/);
});

test('a rider needs a reason away from the customer, without a pin, or without a position', () => {
  const job = { latitude: thamel.lat, longitude: thamel.lng, deliverWithin: 100 };
  const north = (m: number) => ({ lat: thamel.lat + m / 111_195, lng: thamel.lng });
  assert.equal(awayFrom(job, north(80)), null);
  assert.deepEqual(awayFrom(job, north(600)), { why: 'far', meters: 600 });
  assert.deepEqual(awayFrom(job, null), { why: 'position' });
  assert.deepEqual(awayFrom({ ...job, latitude: null }, thamel), { why: 'pin' });
  assert.equal(awayFrom({ ...job, deliverWithin: 0 }, null), null); // switched off
  assert.equal(awayFrom({ ...job, deliverWithin: undefined }, null), null); // a server that doesn't check yet
});
