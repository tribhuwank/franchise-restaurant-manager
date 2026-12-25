import { test } from "node:test";
import assert from "node:assert/strict";
import { awayFrom } from "./arrival.ts";

test("a rider needs a reason away from the customer, without a pin, or without a position", () => {
  const job = { latitude: 27.7154, longitude: 85.3123, deliverWithin: 100 };
  const north = (m: number) => ({ latitude: 27.7154 + m / 111_195, longitude: 85.3123 });
  assert.equal(awayFrom(job, north(80)), null);
  assert.equal(awayFrom(job, north(600)), "You are 600 m from the customer.");
  assert.equal(awayFrom(job, north(1840)), "You are 1.8 km from the customer.");
  assert.match(awayFrom(job, null)!, /position/);
  assert.match(awayFrom({ ...job, latitude: null }, north(0))!, /no place on the map/);
  assert.equal(awayFrom({ ...job, deliverWithin: 0 }, null), null); // switched off
});
