import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fit, tilesFor, toPixels, toPoint } from './map.ts';

const thamel = { lat: 27.7154, lng: 85.3123 }, patan = { lat: 27.6766, lng: 85.3240 };

test('a point goes to pixels and back, so a tap on the map is the right spot', () => {
  const p = toPixels(thamel, 15), q = toPoint(p.x, p.y, 15);
  assert.ok(Math.abs(q.lat - thamel.lat) < 1e-6 && Math.abs(q.lng - thamel.lng) < 1e-6);
  assert.deepEqual([Math.floor(p.x / 256), Math.floor(p.y / 256)], [24149, 13756]);
});

test('the view shows both ends, and its tiles cover it', () => {
  const v = fit([thamel, patan], 360, 260)!;
  const c = toPixels(v.center, v.zoom);
  for (const p of [thamel, patan].map(x => toPixels(x, v.zoom))) assert.ok(Math.abs(p.x - c.x) <= 141 && Math.abs(p.y - c.y) <= 91);
  const tiles = tilesFor(v, 360, 260);
  assert.ok(Math.min(...tiles.map(t => t.left)) <= 0 && Math.max(...tiles.map(t => t.left + 256)) >= 360);
  assert.equal(fit([], 360, 260), null);
});
