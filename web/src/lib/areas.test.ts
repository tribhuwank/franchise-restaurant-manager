import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync } from "node:fs";
import { AREAS, areaFor } from "./areas.ts";

test("every head office page sits in exactly one area", () => {
  const dirs = readdirSync(new URL("../app/(hq)/", import.meta.url), { withFileTypes: true }).filter(d => d.isDirectory()).map(d => "/" + d.name);
  const hrefs = AREAS.flatMap(a => a.pages.map(p => p.href));
  assert.equal(new Set(hrefs).size, hrefs.length, "a page is listed twice");
  for (const d of dirs) assert.ok(hrefs.includes(d), `${d} is missing from the navigation`);
});

test("paths map to their area", () => {
  assert.equal(areaFor("/").key, "home");
  assert.equal(areaFor("/live").key, "sell");
  assert.equal(areaFor("/costing").key, "menu");
  assert.equal(areaFor("/users").key, "admin");
  assert.equal(areaFor("/franchise-sales/12").key, "growth");
});
