import { test } from "node:test";
import assert from "node:assert/strict";
import { existsSync, readdirSync } from "node:fs";
import { MOVED } from "../../../scripts/zones.mjs";
import { HOTEL_BAR, HOTEL_ROLES, hotelGroups } from "./hotel-pages.ts";

const app = new URL("../../../apps/hotel/src/app/hotel-desk/", import.meta.url);
const pages = (role: string, only = false) => hotelGroups(role, only).flatMap(g => g.pages.map(p => p.href));

test("every page of the hotel's site is in the manager's menu", () => {
  const dirs = readdirSync(app, { withFileTypes: true }).filter(d => d.isDirectory()).map(d => `/hotel-desk/${d.name}`);
  assert.deepEqual(["/hotel-desk", ...dirs].toSorted(), pages("Manager").filter(h => h.startsWith("/hotel-desk")).toSorted());
});

test("the front desk sees only the hotel, and not its prices", () => {
  for (const only of [true, false]) assert.deepEqual(pages("FrontDesk", only), ["/hotel-desk", "/hotel-desk/front-desk", "/hotel-desk/services", "/hotel-desk/guest-register"]);
});

test("a manager and a cashier find the way to the restaurant's site", () => {
  for (const role of ["Manager", "Cashier"]) assert.ok(pages(role).includes("/outlet"), role);
  assert.ok(!pages("Cashier").includes("/hotel-desk/rooms"));
});

test("a hotel without a restaurant lists its bills, staff and books, and no restaurant page", () => {
  for (const h of ["/outlet/pos", "/outlet/khata", "/outlet/staff", "/outlet/tax-books", "/outlet/accounts"]) assert.ok(pages("Manager", true).includes(h), h);
  for (const h of ["/outlet", "/outlet/till", "/outlet/kitchen"]) for (const role of HOTEL_ROLES) assert.ok(!pages(role, true).includes(h), `${role} ${h}`);
});

test("no page is listed twice, and the phone's bar leads only to pages everyone has", () => {
  for (const role of HOTEL_ROLES) for (const only of [true, false]) {
    const p = pages(role, only);
    assert.equal(new Set(p).size, p.length, role);
    for (const b of HOTEL_BAR) assert.ok(p.includes(b.href), `${role} ${b.href}`);
  }
});

test("addresses that moved lead to a page that exists", () => {
  for (const to of Object.values(MOVED)) assert.ok(existsSync(new URL(`${to.replace("/hotel-desk/", "")}/page.tsx`, app)), to);
});
