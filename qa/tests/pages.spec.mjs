// Opens every page of every web app, as everyone who has it in their menu, on a phone and on a computer.
// The list comes from the code, so a new page is tested from the day it is made (or this file says what is missing).
import { readdirSync } from "node:fs";
import { AREAS, areasWithout } from "../../web/packages/ui/src/areas.ts";
import { missing } from "../../web/packages/ui/src/part-pages.ts";
import { hotelGroups } from "../../web/packages/ui/src/hotel-pages.ts";
import { outletGroups } from "../../web/packages/ui/src/outlet-pages.ts";
import { data, DESKTOP, expect, healthy, PACKAGES, PHONE, test } from "../lib.mjs";

const APPS = new URL("../../web/apps/", import.meta.url);

/** Every address there is, from the page files: /track/[code] and so on. */
function addresses(app) {
  return readdirSync(new URL(`${app}/src/app/`, APPS), { recursive: true }).map(f => f.replaceAll("\\", "/")).filter(f => /(^|\/)page\.tsx$/.test(f))
    .map(f => "/" + f.replace(/\/?page\.tsx$/, "").split("/").filter(p => !p.startsWith("(")).join("/"));
}
const CUSTOMER = {
  "/order/[outletId]": d => [`/order/${d.thamel}`, `/order/${d.delhi}`], "/book/[outletId]": d => `/book/${d.thamel}`, "/booking/[code]": d => `/booking/${d.codes.booking}`,
  "/breakdown/[token]": d => `/breakdown/${d.sticker}`, "/catering/[code]": d => `/catering/${d.codes.catering}`, "/gift/[code]": d => `/gift/${d.codes.gift}`,
  "/gifts/bought/[code]": d => `/gifts/bought/${d.codes.bought}`, "/help/[code]": d => `/help/${d.codes.help}`, "/hotel/[outletId]": d => `/hotel/${d.thamel}`,
  "/hotel/booking/[code]": d => `/hotel/booking/${d.codes.room}`, "/rtc/[sku]": d => `/rtc/${d.sku}`, "/stop/[token]": () => "/stop/not-a-real-link", "/t/[token]": d => `/t/${d.tableQr}`,
  "/track/[code]": d => [d.codes.track, d.codes.delivery, d.codes.cancelled].map(c => `/track/${c}`), "/wait/[code]": d => `/wait/${d.wait}`,
};
const OUTLET = { hotel: true, only: false };
const hrefs = groups => groups.flatMap(g => g.pages.map(p => p.href));
const STAFF = {
  hq: AREAS.flatMap(a => a.pages.map(p => p.href)).concat("/operations/run"),
  "thamel.manager": [...new Set([...hrefs(outletGroups({ role: "Manager", ...OUTLET })), ...hrefs(hotelGroups("Manager", false))])],
  "thamel.cashier": [...hrefs(outletGroups({ role: "Cashier", ...OUTLET })), "/hotel-desk/front-desk"],
  "thamel.tablemanager": hrefs(outletGroups({ role: "TableManager", ...OUTLET })),
  "thamel.cook": hrefs(outletGroups({ role: "Cook", ...OUTLET })),
  "thamel.rider": hrefs(outletGroups({ role: "Rider", ...OUTLET })),
  "thamel.frontdesk": hrefs(hotelGroups("FrontDesk", false)),
  // The other country has its own taxes, money and payment methods.
  "connaughtplace.manager": hrefs(outletGroups({ role: "Manager", hotel: false, only: false })),
};

test("every page is on the list", () => {
  const listed = new Set(Object.values(STAFF).flat());
  const staff = ["home", "sell", "menu", "money", "people", "growth", "admin", "outlet", "hotel"].flatMap(addresses);
  expect(staff.filter(p => !listed.has(p)), "staff pages nobody opens in this test").toEqual([]);
  expect(addresses("shop").filter(p => p.includes("[") && !CUSTOMER[p]), "customer pages without an example").toEqual([]);
});

for (const [size, name] of [[PHONE, "phone"], [DESKTOP, "computer"]]) {
  for (const [who, pages] of Object.entries(STAFF)) for (const path of pages) {
    test(`${who} ${path} on a ${name}`, async ({ open }) => { await healthy(await open(who, { size }), path === "/operations/run" ? `${path}?outlet=${data().thamel}&run=${data().audit}` : path); });
  }
  for (const address of addresses("shop")) test(`customer ${address} on a ${name}`, async ({ open }) => {
    for (const path of [CUSTOMER[address]?.(data()) ?? address].flat()) await healthy(await open(null, { size }), path);
  });
}
// A restaurant that bought only the outlet core, or the core and one part: every page it has works, and asks for nothing it doesn't have.
const PARTS = PACKAGES.slice(1);
for (const bought of PACKAGES) {
  const off = PARTS.filter(p => p !== bought), name = bought === "none" ? "only the outlet core" : `the outlet core and ${bought}`, size = bought === "none" ? DESKTOP : PHONE;
  const jobs = { hq: areasWithout(off).flatMap(a => a.pages.map(p => p.href)),
    ...Object.fromEntries(["Manager", "Cashier", "TableManager", "Cook", "Rider"].map(role => [`thamel.${role.toLowerCase()}`, hrefs(outletGroups({ role, hotel: bought === "Hotel", only: false, off }))])),
    ...(bought === "Hotel" && { "thamel.frontdesk": hrefs(hotelGroups("FrontDesk", false)) }) };
  for (const [who, pages] of Object.entries(jobs)) for (const path of pages)
    test(`${who} ${path} with ${name}`, async ({ open }) => { await healthy(await open(who, { parts: bought, size }), path); });
  for (const address of addresses("shop").filter(a => !missing(a, off))) test(`customer ${address} with ${name}`, async ({ open }) => {
    for (const path of [CUSTOMER[address]?.(data()) ?? address].flat()) await healthy(await open(null, { parts: bought }), path);
  });
}
test("a page that wasn't bought says so", async ({ open }) => {
  const page = await open("hq", { parts: "none", path: "/royalties" });
  await expect(page.getByText("This isn't part of your package.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Royalties" })).toHaveCount(0);
});
// The shop's other languages have longer words, so they are looked at too.
for (const lang of ["ne", "hi"]) for (const address of addresses("shop")) test(`customer ${address} in ${lang}`, async ({ open }) => {
  await healthy(await open(null, { lang }), [CUSTOMER[address]?.(data()) ?? address].flat()[0]);
});
