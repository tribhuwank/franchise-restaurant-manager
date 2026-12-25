import { test } from "node:test";
import assert from "node:assert/strict";
import { callNumbers, REFUND_PLACES, REFUND_WORDS, refundPlace, refundWords } from "./refund.ts";
import { SHOP_STRINGS } from "./shop-strings.ts";

test("every refund text has Nepali and Hindi", () => {
  const all = [...Object.values(REFUND_WORDS).flatMap(w => [w.title, w.body]), ...Object.values(REFUND_PLACES)];
  assert.deepEqual(all.filter(k => !(k in SHOP_STRINGS)), []);
});

test("only a refund that has been sent is called returned", () => {
  for (const status of ["Due", "Sending", "Failed", "SomethingNew"]) assert.notEqual(refundWords(status).title, "Money returned", status);
  assert.equal(refundWords("Returned").title, "Money returned");
});

test("says where the money goes in the customer's words", () => {
  assert.equal(refundPlace("Wallet"), "Nepali Grains wallet");
  assert.equal(refundPlace("GiftCard"), "Gift card");
  assert.equal(refundPlace("eSewa"), "eSewa");
});

test("the restaurant can be called whatever became of the order; the rider only while the server gives a number", () => {
  assert.deepEqual(callNumbers({ outletPhone: "014512345", delivery: null }), { restaurant: "014512345", rider: null });
  assert.deepEqual(callNumbers({ outletPhone: "014512345", delivery: { riderPhone: "9841000000" } }), { restaurant: "014512345", rider: "9841000000" });
  assert.deepEqual(callNumbers({ outletPhone: null, delivery: { riderPhone: null } }), { restaurant: null, rider: null });
  assert.deepEqual(callNumbers({ outletPhone: "  ", delivery: null }), { restaurant: null, rider: null });
});
