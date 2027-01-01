// Starts the whole app the way customers and staff meet it, on a new database that is thrown away afterwards:
// the real API, the built web apps, and one address in front of them that sends each page to its app.
// Build first:  dotnet build backend/Franchise.slnx  and  npm --prefix web run build
import { spawn, spawnSync } from "node:child_process";
import { createHmac } from "node:crypto";
import { PART_NAMES } from "../web/packages/ui/src/part-pages.ts";
import { createReadStream, existsSync, rmSync, statSync } from "node:fs";
import http from "node:http";
import { tmpdir } from "node:os";
import { dirname, extname, join, normalize } from "node:path";
import { fileURLToPath } from "node:url";
import { MOVED, zoneFor } from "../web/scripts/zones.mjs";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const db = { host: process.env.PGHOST ?? "localhost", port: process.env.PGPORT ?? "5432", user: process.env.PGUSER ?? "postgres", password: process.env.PGPASSWORD ?? "postgres", name: process.env.QA_DATABASE ?? "franchise_qa" };
if (!/^franchise_qa\w*$/.test(db.name)) throw new Error("QA_DATABASE must start with franchise_qa: it is wiped at every start.");
const SHOP_PORT = 3100, API_PORT = 5080, CORE_PORT = 5081, BILLING_PORT = 5099, PORT = 3000;
const ESEWA_KEY = "8gBm/:&EnhH.1/q("; // published by eSewa for everybody's tests

const psql = sql => {
  const r = spawnSync("psql", ["-h", db.host, "-p", db.port, "-U", db.user, "-d", "postgres", "-v", "ON_ERROR_STOP=1", "-qc", sql], { env: { ...process.env, PGPASSWORD: db.password }, stdio: "inherit" });
  if (r.status !== 0) throw new Error("PostgreSQL isn't running, or refused the password. See docs/QA.md.");
};
psql(`DROP DATABASE IF EXISTS ${db.name} WITH (FORCE)`);
psql(`CREATE DATABASE ${db.name}`);
const BILLING_DB = `${db.name}_billing`;
for (const name of [`${BILLING_DB}_c_qa`, BILLING_DB]) psql(`DROP DATABASE IF EXISTS ${name} WITH (FORCE)`);
psql(`CREATE DATABASE ${BILLING_DB}`);
rmSync(new URL(".data.json", import.meta.url), { force: true });

const kids = [];
let ready = false;
const stop = code => { for (const k of kids) k.kill(); process.exit(code); };
process.on("SIGINT", () => stop(0));
process.on("SIGTERM", () => stop(0));
function start(cmd, args, options) {
  const kid = spawn(cmd, args, { stdio: ["ignore", "inherit", "inherit"], ...options });
  kid.on("exit", code => { console.error(`${cmd} stopped (${code})`); stop(1); });
  kids.push(kid);
}

const api = (port, more) => start("dotnet", [join(root, `backend/src/Franchise.Api/bin/${process.env.QA_BUILD ?? "Debug"}/net10.0/Franchise.Api.dll`), "--urls", `http://localhost:${port}`], {
  cwd: join(root, "backend/src/Franchise.Api"),
  env: {
    ...process.env, ASPNETCORE_ENVIRONMENT: "Development",
    ConnectionStrings__Default: `Host=${db.host};Port=${db.port};Database=${db.name};Username=${db.user};Password=${db.password}${port === API_PORT ? "" : ";Maximum Pool Size=10;Connection Idle Lifetime=15"}`, // PostgreSQL takes 100 connections in all, and this starts many servers
    // Every test signs in and orders from one address, so the limits meant for one customer are lifted. The API's own tests check them.
    Auth__LoginsPerMinute: "100000", Shop__RequestsPerMinute: "100000",
    Payments__WatchSeconds: "0", Payments__Esewa__SecretKey: ESEWA_KEY, Payments__Esewa__FormUrl: `http://localhost:${PORT + 9}/esewa`, NepalBilling__Url: `http://localhost:${BILLING_PORT}`, Storage__LocalPath: join(tmpdir(), "franchise-qa-uploads"), Logging__LogLevel__Default: "Warning", ...more,
  },
});
api(API_PORT);
// The same restaurant with only the outlet core, and once with each part it can buy, for the tests that open every page as the client would have it.
// The first API runs the background jobs.
const package_ = (port, parts) => api(port, { Parts: parts, Database__MigrateAndSeedOnStartup: "false", Accounting__PostMinutes: "0", Bookings__SweepMinutes: "0", Cbms__SendSeconds: "0", Delivery__DispatchSeconds: "0", Inventory__ReorderMinutes: "0", NepalBilling__RetrySeconds: "0", Privacy__CleanHours: "0", Refunds__RemindMinutes: "0", Campaigns__SweepSeconds: "0" });
// The separate tax billing program, with one company in it. Its PAN is the one setup.mjs gives the Nepali outlets.
const billing = { cwd: join(root, "billing/src/NepalBilling"), env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development", Billing__SignInsPerMinute: "100000", ADMIN_PASSWORD: "Billing-test-2083",
  ConnectionStrings__Default: `Host=${db.host};Port=${db.port};Database=${BILLING_DB};Username=${db.user};Password=${db.password}`, Logging__LogLevel__Default: "Warning" } };
const BILLING_DLL = join(root, `billing/src/NepalBilling/bin/${process.env.QA_BUILD ?? "Debug"}/net10.0/NepalBilling.dll`);
if (spawnSync("dotnet", [BILLING_DLL, "create-company", "qa", "Test Foods Pvt Ltd", "600000001", "Test Road 1", "asha"], { ...billing, stdio: "inherit" }).status !== 0) throw new Error("The billing program isn't built: dotnet build billing/src/NepalBilling");
start("dotnet", [BILLING_DLL, "--urls", `http://localhost:${BILLING_PORT}`], billing);
start(process.execPath, [join(root, "web/node_modules/next/dist/bin/next"), "start", "-p", String(SHOP_PORT)], {
  cwd: join(root, "web/apps/shop"), env: { ...process.env, API_INTERNAL_URL: `http://localhost:${API_PORT}`, NEXT_TELEMETRY_DISABLED: "1" },
});

const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript", ".css": "text/css", ".txt": "text/plain", ".png": "image/png", ".svg": "image/svg+xml", ".woff2": "font/woff2", ".json": "application/json", ".ico": "image/x-icon" };
const isFile = f => existsSync(f) && statSync(f).isFile();
http.createServer((req, res) => {
  const [path, query] = (req.url ?? "/").split("?");
  const go = to => { res.writeHead(308, { location: to + (query ? `?${query}` : "") }); res.end(); };
  if (MOVED[path]) return go(MOVED[path]);
  if (path.length > 1 && path.endsWith("/")) return go(path.slice(0, -1));
  const zone = zoneFor(path);
  if (zone) {
    const out = join(root, "web/apps", zone.key, "out"), rel = normalize(decodeURIComponent(path.replace(`/_z/${zone.key}`, "")));
    const file = [`${rel}.html`, join(rel, "index.html"), rel].map(f => join(out, f)).find(f => f.startsWith(out) && isFile(f));
    if (!file) { res.writeHead(404); return res.end("Not found"); }
    res.writeHead(200, { "content-type": TYPES[extname(file)] ?? "application/octet-stream" });
    return createReadStream(file).pipe(res);
  }
  const up = http.request({ host: "localhost", port: SHOP_PORT, path: req.url, method: req.method, headers: req.headers }, r => { res.writeHead(r.statusCode ?? 502, r.headers); r.pipe(res); });
  up.on("error", () => { if (!res.headersSent) res.writeHead(502); res.end(); });
  req.pipe(up);
}).listen(PORT, async () => {
  const answer = async (...addresses) => {
    while (!(await Promise.all(addresses.map(u => fetch(u).then(r => r.ok, () => false)))).every(Boolean)) await new Promise(r => setTimeout(r, 500));
  };
  await answer(`http://localhost:${API_PORT}/health`, `http://localhost:${SHOP_PORT}/about`);
  const packages = ["none", ...Object.keys(PART_NAMES)]; // the order of PACKAGES in lib.mjs
  packages.forEach((parts, i) => package_(CORE_PORT + i, parts)); // once the database is made
  await answer(`http://localhost:${BILLING_PORT}/health`, ...packages.map((_, i) => `http://localhost:${CORE_PORT + i}/health`));
  ready = true;
  console.log(`The whole app is on http://localhost:${PORT}`);
});
// Playwright waits for this address, so no test starts before all three parts answer. It also plays eSewa: the customer
// "pays" at once and comes back with an answer signed with eSewa's public test key, the way eSewa's own test site does.
http.createServer((req, res) => {
  if (!req.url.startsWith("/esewa")) { res.writeHead(ready ? 200 : 503); return res.end(); }
  let body = "";
  req.on("data", d => { body += d; }).on("end", () => {
    const f = Object.fromEntries(new URLSearchParams(body)), sign = text => createHmac("sha256", ESEWA_KEY).update(text).digest("base64");
    if (sign(`total_amount=${f.total_amount},transaction_uuid=${f.transaction_uuid},product_code=${f.product_code}`) !== f.signature) { res.writeHead(400); return res.end("Wrong signature"); }
    const answer = { transaction_code: "QA00001", status: "COMPLETE", total_amount: f.total_amount, transaction_uuid: f.transaction_uuid, product_code: f.product_code, signed_field_names: "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names" };
    answer.signature = sign(answer.signed_field_names.split(",").map(n => `${n}=${answer[n]}`).join(","));
    res.writeHead(303, { location: `${f.success_url}?data=${encodeURIComponent(Buffer.from(JSON.stringify(answer)).toString("base64"))}` });
    res.end();
  });
}).listen(PORT + 9);
