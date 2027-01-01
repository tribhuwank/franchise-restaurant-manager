// What every test shares: signing in, talking to the API, and noticing anything that goes wrong on a page.
import { readFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { expect, test as base } from "playwright/test";

export const API = "http://localhost:5080", CORE_API = "http://localhost:5081"; // CORE_API: the same restaurant without the parts it can buy
export const PASSWORD = "ChangeMe123!"; // the made-up staff of an empty development database (Data/Seed.cs)
export const PHONE = { width: 390, height: 844 }, DESKTOP = { width: 1366, height: 900 };

const tokens = new Map();
export function signIn(username) {
  if (!tokens.has(username)) tokens.set(username, request("POST", "/api/auth/login", { username, password: PASSWORD }));
  return tokens.get(username);
}
async function request(method, path, body, token) {
  const res = await fetch(API + path, { method, headers: { "content-type": "application/json", ...(token && { authorization: `Bearer ${token}` }) }, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await res.text();
  if (!res.ok) throw new Error(`${method} ${path} answered ${res.status}: ${text.slice(0, 400)}`);
  return text ? JSON.parse(text) : null;
}
/** Calls the API as someone (or as a customer, without a name). */
export const as = username => Object.fromEntries(["GET", "POST", "PUT"].map(m => [m.toLowerCase(), async (path, body) => request(m, path, body, username && (await signIn(username)).token)]));

export function sql(query) {
  const env = { ...process.env, PGPASSWORD: process.env.PGPASSWORD ?? "postgres" };
  const r = spawnSync("psql", ["-h", process.env.PGHOST ?? "localhost", "-p", process.env.PGPORT ?? "5432", "-U", process.env.PGUSER ?? "postgres", "-d", process.env.QA_DATABASE ?? "franchise_qa", "-v", "ON_ERROR_STOP=1", "-Atqc", query], { env, encoding: "utf8" });
  if (r.status !== 0) throw new Error(r.stderr);
  return r.stdout.trim();
}

/** The records made by setup.mjs. */
export const data = () => JSON.parse(readFileSync(new URL(".data.json", import.meta.url), "utf8"));

const PIXEL = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=", "base64");
// Answers that are no fault: the shop asks for a key that is only there once browser alerts are set up, a bill has no tax invoice
// until somebody makes one, and a customer has no wallet until their number is checked.
const EXPECTED = [/404 .*\/api\/shop\/push-key$/, /404 GET .*\/orders\/\d+\/invoice$/, /403 GET .*\/api\/shop\/account\/wallet$/];

/** Notes every script error, failed request and server error of a page. Nothing outside this computer is reached: map tiles become a dot. */
export async function watch(page) {
  const problems = [];
  await page.route(u => u.hostname !== "localhost", r => r.request().resourceType() === "image" ? r.fulfill({ contentType: "image/png", body: PIXEL }) : r.abort());
  page.on("pageerror", e => problems.push(`script error: ${e.message}`));
  page.on("console", m => { if (m.type() === "error" && !/Failed to load resource/.test(m.text())) problems.push(`console: ${m.text().slice(0, 300)}`); });
  page.on("response", r => { if (r.status() >= 400 && !EXPECTED.some(x => x.test(`${r.status()} ${r.request().method()} ${r.url()}`))) problems.push(`${r.request().method()} ${r.url()} answered ${r.status()}`); });
  page.on("requestfailed", r => {
    const why = r.failure()?.errorText;
    if (new URL(r.url()).hostname === "localhost" && why !== "net::ERR_ABORTED") problems.push(`${r.url()} failed: ${why}`);
  });
  return problems;
}

/** A browser tab for one person, on a phone or a computer. Everything that goes wrong on it fails the test at the end. */
export const test = base.extend({
  open: async ({ browser }, use, info) => {
    const all = [];
    await use(async (username, { size = PHONE, lang, location, path, core } = {}) => {
      const context = await browser.newContext({ viewport: size, hasTouch: size === PHONE, isMobile: size === PHONE, serviceWorkers: "block",
        ...(location && { geolocation: location, permissions: ["geolocation"] }) });
      const session = username ? await signIn(username) : null;
      await context.addInitScript(([s, l]) => {
        if (s) { sessionStorage.setItem("outlet.session", s); sessionStorage.setItem("franchise.session", s); }
        if (l) localStorage.setItem("ng.lang", l);
      }, [session && JSON.stringify(session), lang]);
      const page = await context.newPage();
      const problems = await watch(page);
      if (core) await page.route(`${API}/**`, r => r.continue({ url: r.request().url().replace(API, CORE_API) }));
      all.push({ context, problems, who: username ?? "customer" });
      page.problems = problems;
      if (path) await page.goto(path);
      return page;
    });
    for (const x of all) await x.context.close();
    if (info.status === info.expectedStatus) expect(all.flatMap(x => x.problems.map(p => `${x.who}: ${p}`)), "nothing goes wrong behind the screen").toEqual([]);
  },
});
export { expect };
