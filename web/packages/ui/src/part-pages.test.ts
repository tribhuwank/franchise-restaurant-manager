import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { AREAS, areasWithout } from "./areas.ts";
import { JOBS, OUTLET_GROUPS, outletBar, outletGroups } from "./outlet-pages.ts";
import { missing, PART_NAMES, partOf, without, type Part } from "./part-pages.ts";

const PARTS = Object.keys(PART_NAMES) as Part[];
const menus = [...AREAS.flatMap(a => a.pages), ...OUTLET_GROUPS.flatMap(g => g.pages), ...Object.values(JOBS).flatMap(j => j.pages)];

test("the names of the parts are the server's", () => {
  const cs = readFileSync(new URL("../../../../backend/src/Franchise.Api/Hosting/Parts.cs", import.meta.url), "utf8");
  assert.deepEqual([...cs.matchAll(/^ {4}(\w+) = \d+,/gm)].map(m => m[1]).filter(n => n !== "None"), PARTS);
});

test("every part has pages in a menu, and head office's menu loses exactly those", () => {
  for (const p of PARTS) assert.ok(menus.some(m => partOf(m.href) === p), p);
  assert.deepEqual(areasWithout([]), AREAS.map(a => ({ ...a })));
  const left = areasWithout(PARTS);
  assert.ok(left.every(a => a.pages.length > 0 && a.pages.some(p => p.href === a.home)));
  assert.deepEqual(left.flatMap(a => a.pages.map(p => p.href)), AREAS.flatMap(a => a.pages.map(p => p.href)).filter(h => !partOf(h)));
});

test("the outlet core keeps what is needed to sell, for everyone who works there", () => {
  const core = outletGroups({ role: "Manager", hotel: false, only: false, off: PARTS }).flatMap(g => g.pages.map(p => p.href));
  for (const h of ["/outlet", "/outlet/till", "/outlet/tables", "/outlet/kitchen", "/outlet/menu", "/outlet/pos", "/outlet/customers", "/outlet/khata", "/outlet/daily", "/outlet/staff", "/outlet/tax-books"]) assert.ok(core.includes(h), h);
  assert.equal(core.filter(h => partOf(h)).length, 0);
  assert.ok(!outletGroups({ role: "Manager", hotel: false, only: false, off: ["Stock"] }).some(g => g.pages.some(p => /stock|recipe/i.test(p.label))));
  for (const role of Object.keys(JOBS)) assert.ok(outletGroups({ role, hotel: false, only: false, off: PARTS }).flatMap(g => g.pages).length > 0, role);
  assert.ok(outletBar({ role: "Manager", hotel: false, only: false, off: PARTS }).every(p => !partOf(p.href)));
});

test("a page's own pages belong with it, and one that only starts the same does not", () => {
  assert.equal(partOf("/outlet/payroll/12"), "Staff");
  assert.equal(partOf("/outlet/staff"), undefined);
  assert.equal(partOf("/outlet/accounts-old"), undefined);
  assert.equal(missing("/waste", ["Staff"]), undefined);
  assert.equal(missing("/waste", null), undefined);
  assert.equal(missing("/central-kitchen", ["Stock"]), "Stock"); // it lists the ingredients of Stock and recipes
  assert.equal(missing("/central-kitchen", ["Franchise"]), "Franchise");
  assert.equal(missing("/central-kitchen", ["Online"]), undefined);
  assert.deepEqual(without([{ href: "/waste" }, { href: "/menu" }], ["Stock"]), [{ href: "/menu" }]);
});
