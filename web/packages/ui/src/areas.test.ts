import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync } from "node:fs";
import { AREAS, areaFor } from "./areas.ts";

test("every area app's pages are in its sidebar, and no page is listed twice", () => {
  const hrefs = AREAS.flatMap(a => a.pages.map(p => p.href));
  assert.equal(new Set(hrefs).size, hrefs.length, "a page is listed twice");
  for (const area of AREAS) {
    const app = new URL(`../../../apps/${area.key}/src/app/`, import.meta.url);
    const dirs = readdirSync(app, { withFileTypes: true }).filter(d => d.isDirectory()).map(d => "/" + d.name);
    const own = area.pages.map(p => p.href);
    for (const d of dirs) assert.ok(own.includes(d), `${d} is in the ${area.key} app but not in its sidebar`);
    for (const h of own) if (h !== "/") assert.ok(dirs.includes(h), `${h} is in the ${area.key} sidebar but not in its app`);
  }
});

test("paths map to their area", () => {
  assert.equal(areaFor("/").key, "home");
  assert.equal(areaFor("/live").key, "sell");
  assert.equal(areaFor("/costing").key, "menu");
  assert.equal(areaFor("/users").key, "admin");
  assert.equal(areaFor("/franchise-sales/12").key, "growth");
});
