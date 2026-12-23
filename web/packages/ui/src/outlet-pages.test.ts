import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync } from "node:fs";
import { firstPage, OUTLET_GROUPS, outletBar, outletGroups, type OutletSite } from "./outlet-pages.ts";

const pages = (site: OutletSite) => outletGroups(site).flatMap(g => g.pages.map(p => p.href));
const all = OUTLET_GROUPS.flatMap(g => g.pages.map(p => p.href));

test("every page of the outlet site is in its menu", () => {
  const dirs = readdirSync(new URL("../../../apps/outlet/src/app/outlet/", import.meta.url), { withFileTypes: true }).filter(d => d.isDirectory()).map(d => `/outlet/${d.name}`);
  assert.deepEqual(dirs.toSorted(), all.filter(h => h !== "/outlet").toSorted());
});

test("a restaurant sees no hotel pages, and one with rooms sees everything", () => {
  assert.ok(!pages({ desk: false, hotel: false, only: false }).includes("/outlet/hotel"));
  assert.deepEqual(pages({ desk: false, hotel: true, only: false }), all);
  assert.equal(firstPage({ desk: false, hotel: true, only: false }), "/outlet");
});

test("a hotel without a restaurant keeps its rooms, bills, staff and books only", () => {
  const site = { desk: false, hotel: true, only: true }, p = pages(site);
  assert.equal(firstPage(site), "/outlet/hotel");
  for (const h of ["/outlet/rooms", "/outlet/services", "/outlet/pos", "/outlet/khata", "/outlet/maintenance", "/outlet/staff", "/outlet/tax-books", "/outlet/accounts", "/outlet/notices"]) assert.ok(p.includes(h), h);
  for (const h of ["/outlet", "/outlet/till", "/outlet/tables", "/outlet/kitchen", "/outlet/menu", "/outlet/deliveries", "/outlet/buying"]) assert.ok(!p.includes(h), h);
});

test("the front desk sees the desk, the services and the guest register, whatever the outlet has", () => {
  for (const only of [true, false]) for (const hotel of [true, false]) assert.deepEqual(pages({ desk: true, hotel, only }), ["/outlet/hotel", "/outlet/services", "/outlet/guest-register"]);
});

test("the phone's bar only leads to pages in the menu", () => {
  for (const site of [{ desk: true, hotel: true, only: false }, { desk: false, hotel: true, only: true }, { desk: false, hotel: false, only: false }])
    for (const b of outletBar(site)) assert.ok(pages(site).includes(b.href), b.href);
});
