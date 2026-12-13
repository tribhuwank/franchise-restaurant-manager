import { test } from "node:test";
import assert from "node:assert/strict";
import { zoneFor } from "./zones.mjs";
import { gatewayCaddyfile } from "./gateway.mjs";

test("requests go to the right app", () => {
  assert.equal(zoneFor("/")?.key, "home");
  assert.equal(zoneFor("/costing")?.key, "menu");
  assert.equal(zoneFor("/operations/run?x=1")?.key, "people");
  assert.equal(zoneFor("/_z/sell/_next/static/a.js")?.key, "sell");
  assert.equal(zoneFor("/order/1"), null);
  assert.equal(zoneFor("/track/AB12"), null);
  assert.equal(zoneFor("/areasx"), null);
});

test("the gateway config names every area and falls back to the shop", () => {
  const c = gatewayCaddyfile();
  for (const z of ["home", "sell", "menu", "money", "people", "growth", "admin"]) assert.match(c, new RegExp(`/srv/${z}`));
  assert.match(c, /reverse_proxy \{\$SHOP_UPSTREAM:shop:3000\}/);
});
