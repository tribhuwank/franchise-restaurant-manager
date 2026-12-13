import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { SHOP_DYNAMIC, SHOP_STRINGS } from "./shop-strings.ts";

// Every customer-website text that goes through t()/tr()/<Tr> must have Nepali and Hindi.
const shop = join(import.meta.dirname, "..", "app", "(shop)");
const files = (readdirSync(shop, { recursive: true }) as string[]).filter(f => f.endsWith(".tsx")).map(f => join(shop, f));
const used = new Set<string>(SHOP_DYNAMIC);
for (const f of files) {
  const s = readFileSync(f, "utf8");
  for (const m of s.matchAll(/(?<![\w.])(?:t|tr)\(\s*"((?:[^"\\]|\\.)*)"/g)) used.add(JSON.parse(`"${m[1]}"`));
  for (const m of s.matchAll(/<Tr>([^<]+)<\/Tr>/g)) used.add(m[1]);
}
const gaps = (s: string) => [...s.matchAll(/\{(\w+)\}/g)].map(m => m[1]).sort().join(",");

test("every text on the customer website has Nepali and Hindi", () => {
  assert.ok(used.size > 200, `only found ${used.size} keys; is the scan broken?`);
  assert.deepEqual([...used].filter(k => !(k in SHOP_STRINGS)), []);
});

test("translations keep the same {gaps} as the English", () => {
  const bad = Object.entries(SHOP_STRINGS).filter(([en, [ne, hi]]) => gaps(en) !== gaps(ne) || gaps(en) !== gaps(hi) || !ne || !hi);
  assert.deepEqual(bad.map(([en]) => en), []);
});
