import { test } from "node:test";
import assert from "node:assert/strict";
import { frames, SCENES, scenesFor } from "./cook-scenes.ts";

const DELIVERY = ["Order received", "Cooking", "Packed, waiting for the rider", "On the way", "Delivered"], PICKUP = ["Order received", "Cooking", "Ready to collect", "Collected"];
const order = (labels: string[], step: number, more = {}) => ({ status: "Preparing", step, delivery: null, steps: labels.map((label, i) => ({ label, at: i < step ? "2026-12-25T10:00:00Z" : null })), ...more });

test("every step of an order has its cartoon", () => {
  assert.deepEqual(DELIVERY.slice(0, 4).map((_, i) => scenesFor(order(DELIVERY, i))), [["received"], ["chop", "toss", "steam"], ["packed"], ["onway"]]);
  assert.deepEqual(scenesFor(order(PICKUP, 2)), ["ready"]);
  assert.deepEqual(scenesFor(order(PICKUP, 3, { steps: PICKUP.map(label => ({ label, at: "2026-12-25T10:00:00Z" })) })), ["enjoy"]);
});

test("no happy cartoon for an order that is unpaid, cancelled or couldn't be delivered", () => {
  assert.deepEqual(scenesFor(order(DELIVERY, 0, { status: "AwaitingPayment" })), []);
  assert.deepEqual(scenesFor(order(DELIVERY, 1, { status: "Cancelled" })), []);
  assert.deepEqual(scenesFor(order(DELIVERY, 3, { delivery: { status: "Failed" } })), []);
});

test("every motion is drawable on the phone and ends where it starts", () => {
  for (const [name, layers] of Object.entries(SCENES)) layers.forEach((l, i) => {
    if (!l.motion) return;
    const where = `${name} layer ${i}`, m = l.motion, f = frames(m);
    for (const v of [m.x, m.y, m.turn, m.size, m.fade]) assert.ok(!v || v.length === m.t.length, `${where}: a value for each moment`);
    assert.equal(f[0].t, 0); assert.equal(f[f.length - 1].t, 1);
    assert.ok(f.every((x, k) => k === 0 || x.t > f[k - 1].t), `${where}: moments go forward`);
    const a = f[0], b = f[f.length - 1];
    // The road's own spacing and steam that has faded out may start over unseen.
    const unseen = b.fade === 0 || Math.abs(b.x - a.x) === 80;
    assert.ok(unseen || (a.x === b.x && a.y === b.y && a.size === b.size && a.fade === b.fade), `${where}: jumps when it starts again`);
    // The four-pointed star by the bag looks the same after a quarter turn; everything else needs a whole one.
    assert.ok((b.turn - a.turn) % (name === "packed" ? 90 : 360) === 0, `${where}: turns back when it starts again`);
  });
});
