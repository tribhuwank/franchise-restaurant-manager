import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync } from "node:fs";
import { firstPage, JOBS, OUTLET_GROUPS, type Job, outletBar, outletGroups, type OutletSite } from "./outlet-pages.ts";

const pages = (site: OutletSite) => outletGroups(site).flatMap(g => g.pages.map(p => p.href));
const all = OUTLET_GROUPS.flatMap(g => g.pages.map(p => p.href));

test("every page of the outlet site is in somebody's menu", () => {
  const dirs = readdirSync(new URL("../../../apps/outlet/src/app/outlet/", import.meta.url), { withFileTypes: true }).filter(d => d.isDirectory()).map(d => `/outlet/${d.name}`);
  const menus = new Set([...all, ...Object.values(JOBS).flatMap(j => j.pages.map(p => p.href))]);
  assert.deepEqual(dirs.toSorted(), [...menus].filter(h => h !== "/outlet").toSorted());
});

test("a restaurant sees no hotel pages, and one with rooms sees everything", () => {
  assert.ok(!pages({ role: "Manager", hotel: false, only: false }).includes("/outlet/hotel"));
  assert.deepEqual(pages({ role: "Manager", hotel: true, only: false }), all);
  assert.equal(firstPage({ role: "Manager", hotel: true, only: false }), "/outlet");
});

test("a hotel without a restaurant keeps its rooms, bills, staff and books only", () => {
  const site = { role: "Manager", hotel: true, only: true }, p = pages(site);
  assert.equal(firstPage(site), "/outlet/hotel");
  for (const h of ["/outlet/rooms", "/outlet/services", "/outlet/pos", "/outlet/khata", "/outlet/maintenance", "/outlet/staff", "/outlet/tax-books", "/outlet/accounts", "/outlet/notices"]) assert.ok(p.includes(h), h);
  for (const h of ["/outlet", "/outlet/till", "/outlet/tables", "/outlet/kitchen", "/outlet/menu", "/outlet/deliveries", "/outlet/buying"]) assert.ok(!p.includes(h), h);
});

test("the front desk sees the desk, the services and the guest register, whatever the outlet has", () => {
  for (const only of [true, false]) for (const hotel of [true, false]) assert.deepEqual(pages({ role: "FrontDesk", hotel, only }), ["/outlet/hotel", "/outlet/services", "/outlet/guest-register"]);
});

test("each job opens on its own dashboard", () => {
  const first = { TableManager: "/outlet/floor", Cook: "/outlet/kitchen", Cashier: "/outlet/counter", Rider: "/outlet/rides", FrontDesk: "/outlet/hotel" };
  for (const [role, href] of Object.entries(first)) assert.equal(firstPage({ role, hotel: false, only: false }), href, role);
});

test("nobody but the manager sees staff, pay, the books or the menu's prices", () => {
  for (const role of Object.keys(JOBS)) for (const hotel of [true, false]) for (const only of [true, false])
    for (const h of ["/outlet", "/outlet/staff", "/outlet/payroll", "/outlet/accounts", "/outlet/day-close", "/outlet/menu", "/outlet/buying", "/outlet/rooms", "/outlet/tax-books"]) assert.ok(!pages({ role, hotel, only }).includes(h), `${role} ${h}`);
});

test("the table manager has no page that takes money", () => {
  for (const h of ["/outlet/pos", "/outlet/khata", "/outlet/counter"]) assert.ok(!pages({ role: "TableManager", hotel: true, only: false }).includes(h), h);
});

test("a cashier is also the front desk where there are rooms", () => {
  assert.ok(!pages({ role: "Cashier", hotel: false, only: false }).includes("/outlet/hotel"));
  assert.ok(pages({ role: "Cashier", hotel: true, only: false }).includes("/outlet/hotel"));
  const only = { role: "Cashier", hotel: true, only: true };
  assert.equal(firstPage(only), "/outlet/hotel");
  for (const h of ["/outlet/till", "/outlet/tables", "/outlet/counter"]) assert.ok(!pages(only).includes(h), h);
});

test("the phone's bar only leads to pages in the menu", () => {
  for (const role of ["Manager", ...Object.keys(JOBS) as Job[]]) for (const hotel of [true, false]) for (const only of [true, false]) {
    const site = { role, hotel, only: hotel && only }, bar = outletBar(site);
    assert.ok(bar.length > 0 && bar.length <= 4, role);
    for (const b of bar) assert.ok(pages(site).includes(b.href), `${role} ${b.href}`);
  }
});
