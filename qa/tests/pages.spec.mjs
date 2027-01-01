// Opens every page of every web app, as everyone who has it in their menu, on a phone and on a computer.
// The list comes from the code, so a new page is tested from the day it is made (or this file says what is missing).
import { readdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { DEFAULT_THEME } from "../../web/packages/ui/src/brand.ts";
import { AREAS, areasWithout } from "../../web/packages/ui/src/areas.ts";
import { missing } from "../../web/packages/ui/src/part-pages.ts";
import { hotelGroups } from "../../web/packages/ui/src/hotel-pages.ts";
import { outletGroups } from "../../web/packages/ui/src/outlet-pages.ts";
import { data, DESKTOP, expect, PHONE, test } from "../lib.mjs";

const AXE = readFileSync(createRequire(import.meta.url).resolve("axe-core/axe.min.js"), "utf8");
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

async function healthy(page, path) {
  await page.goto(path);
  await page.waitForLoadState("networkidle", { timeout: 8_000 }).catch(() => {}); // some pages keep asking for news
  await expect(page.locator("main, .login, h1").filter({ visible: true }).first()).toBeVisible();
  await expect(page.getByText(/^Loading\b/).filter({ visible: true }), "still loading").toHaveCount(0);
  await expect.soft(page.locator("p.err, div.err").filter({ visible: true, hasNotText: /^$/ }), "an error is shown").toHaveCount(0);
  await expect.soft(page.getByLabel("Password", { exact: true }), "asked to sign in again").toHaveCount(0);
  const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect.soft(wide, "the page is wider than the screen, by this many pixels").toBeLessThanOrEqual(1);
  if (!(await page.evaluate(() => "axe" in window))) await page.evaluate(AXE);
  // Left out: a trial rule about button names, and scrolling with the keyboard, which Chrome and Firefox do by themselves.
  const found = await page.evaluate(() => window.axe.run(document, { runOnly: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"], resultTypes: ["violations"],
    rules: { "label-content-name-mismatch": { enabled: false }, "scrollable-region-focusable": { enabled: false } } }));
  // White on the restaurant's own orange is their choice: the Theme page asks for 3 to 1 there, not 4.5.
  const brand = n => n.any[0]?.data?.fgColor === "#ffffff" && n.any[0].data.bgColor === DEFAULT_THEME.primary;
  for (const v of found.violations) if (v.id === "color-contrast") v.nodes = v.nodes.filter(n => !brand(n));
  const bad = found.violations.filter(v => v.nodes.length && ["critical", "serious"].includes(v.impact)).map(v => `${v.id} (${v.help}): ${v.nodes.slice(0, 3).map(n => `${n.target.join(" ")} ${n.any[0]?.message ?? ""}`).join(" | ")}${v.nodes.length > 3 ? ` and ${v.nodes.length - 3} more` : ""}`);
  expect.soft(bad, "people with poor sight, or using a keyboard or screen reader, can use it").toEqual([]);
}

for (const [size, name] of [[PHONE, "phone"], [DESKTOP, "computer"]]) {
  for (const [who, pages] of Object.entries(STAFF)) for (const path of pages) {
    test(`${who} ${path} on a ${name}`, async ({ open }) => { await healthy(await open(who, { size }), path === "/operations/run" ? `${path}?outlet=${data().thamel}&run=${data().audit}` : path); });
  }
  for (const address of addresses("shop")) test(`customer ${address} on a ${name}`, async ({ open }) => {
    for (const path of [CUSTOMER[address]?.(data()) ?? address].flat()) await healthy(await open(null, { size }), path);
  });
}
// A restaurant that bought only the outlet core: every page it has works, and asks for nothing it doesn't have.
const NONE = ["Stock", "Online", "Staff", "Accounts", "Regulars", "Hotel", "Franchise"], CORE = { hotel: false, only: false, off: NONE };
const jobs = { hq: areasWithout(NONE).flatMap(a => a.pages.map(p => p.href)),
  ...Object.fromEntries(["Manager", "Cashier", "TableManager", "Cook"].map(role => [`thamel.${role.toLowerCase()}`, hrefs(outletGroups({ role, ...CORE }))])) };
for (const [who, pages] of Object.entries(jobs)) for (const path of pages)
  test(`${who} ${path} with only the outlet core`, async ({ open }) => { await healthy(await open(who, { core: true, size: DESKTOP }), path); });
for (const address of addresses("shop").filter(a => !missing(a, NONE))) test(`customer ${address} with only the outlet core`, async ({ open }) => {
  for (const path of [CUSTOMER[address]?.(data()) ?? address].flat()) await healthy(await open(null, { core: true }), path);
});
test("a page that wasn't bought says so", async ({ open }) => {
  const page = await open("hq", { core: true, path: "/royalties" });
  await expect(page.getByText("This isn't part of your package.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Royalties" })).toHaveCount(0);
});
// The shop's other languages have longer words, so they are looked at too.
for (const lang of ["ne", "hi"]) for (const address of addresses("shop")) test(`customer ${address} in ${lang}`, async ({ open }) => {
  await healthy(await open(null, { lang }), [CUSTOMER[address]?.(data()) ?? address].flat()[0]);
});
