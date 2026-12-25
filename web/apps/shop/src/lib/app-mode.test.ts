import { test } from "node:test";
import assert from "node:assert/strict";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import vm from "node:vm";
import { zoneFor } from "../../../../scripts/zones.mjs";
import { appMode } from "./app-mode.ts";

const IPHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Mobile/15E148 Safari/604.1";
const MAC = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Safari/605.1.15";
const ANDROID = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Mobile Safari/537.36";
const on = (ua: string, more = {}) => appMode({ standalone: false, prompt: false, ua, touch: 5, ...more });

test("each phone gets the install offer it can use", () => {
  assert.equal(on(IPHONE), "iphone");
  assert.equal(on(MAC), "iphone", "an iPad says it's a Mac");
  assert.equal(on(MAC, { touch: 0 }), "none");
  assert.equal(on(ANDROID), "android");
  assert.equal(on(ANDROID, { prompt: true }), "prompt");
  assert.equal(on(IPHONE + " [FBAN/FBIOS;FBAV/500.0]"), "none", "Facebook's own browser can't do it");
  assert.equal(on(IPHONE, { standalone: true }), "app");
});

// The worker, run with a pretend browser around it.
const root = join(import.meta.dirname, "..", "..");
type Ev = { request?: { mode: string; url: string }; respondWith?: (r: Promise<unknown>) => void; waitUntil?: (p: Promise<unknown>) => void };
function worker(net: () => Promise<unknown>) {
  const on: Record<string, (e: Ev) => void> = {}, stored: string[] = [];
  const cache = { add: async (r: { url: string }) => { stored.push(r.url); } };
  const ctx = vm.createContext({ URL, Promise, console, fetch: net, Request: class { url: string; constructor(u: string) { this.url = u; } },
    caches: { open: async () => cache, keys: async () => [], match: async (u: string) => stored.includes(u) ? `kept ${u}` : undefined },
    self: { addEventListener: (k: string, f: (e: Ev) => void) => { on[k] = f; }, skipWaiting() {}, clients: { claim() {} } } });
  vm.runInContext(readFileSync(join(root, "public", "sw.js"), "utf8") + "\n;globalThis.PAGES = PAGES;", ctx);
  const start = async () => { let p: Promise<unknown> = Promise.resolve(); on.install({ waitUntil: x => { p = x; } }); await p; };
  const ask = (mode: string, path: string) => { let got: Promise<unknown> | null = null; on.fetch({ request: { mode, url: `https://shop.test${path}` }, respondWith: r => { got = r; } }); return got as Promise<unknown> | null; };
  return { start, ask, stored, pages: [...(ctx as { PAGES: string[] }).PAGES] };
}

test("the worker covers exactly the customer pages, never head office, outlet or hotel desk pages", () => {
  const { pages } = worker(async () => "live");
  const real = readdirSync(join(root, "src", "app", "(shop)"), { withFileTypes: true }).filter(d => d.isDirectory()).map(d => d.name).sort();
  assert.deepEqual([...pages].sort(), real);
  for (const p of pages) assert.equal(zoneFor(`/${p}`), null, `/${p} belongs to another site`);
});

test("live when there's internet, the offline page when there isn't, and nothing else is ever kept", async () => {
  let up = true;
  const w = worker(async () => { if (!up) throw new TypeError("offline"); return "live"; });
  await w.start();
  assert.equal(await w.ask("navigate", "/order/1"), "live");
  up = false;
  assert.equal(await w.ask("navigate", "/track/abc"), "kept /offline.html");
  assert.equal(w.ask("navigate", "/orders"), null);
  assert.equal(w.ask("navigate", "/outlet"), null);
  assert.equal(w.ask("cors", "/api/shop/outlets"), null, "menus and prices are never answered by the worker");
  assert.deepEqual(w.stored, ["/offline.html"]);
  assert.ok(existsSync(join(root, "public", "offline.html")));
});
