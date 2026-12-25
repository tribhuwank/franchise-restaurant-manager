// Is it still quick when the restaurants are busy and have been open for a year?
//   node load.mjs           with the app running (npm run serve)
// 1. Adds a year of sales: 100,000 orders over the four outlets. 2. Opens every address the apps read from, as head office and
// as a manager. 3. Lets 40 people order, watch their order and work in the kitchen at the same time for 15 seconds.
import { API, as, data, signIn, sql } from "./lib.mjs";
import setup from "./setup.mjs";

const ORDERS = Number(process.env.ORDERS ?? 100_000), SLOWEST = 2000, P95 = 1000;
await setup();
const d = data(), failed = [];

if (Number(sql(`SELECT count(*) FROM selling."Orders"`)) < ORDERS) {
  const began = Date.now();
  sql(`
    INSERT INTO selling."Orders" ("OutletId","Number","Type","Status","PaymentMethod","Currency","Subtotal","Tax","Total","CreatedAt","UpdatedAt","ReceivedAt","ContactName","ContactPhone","Online")
    SELECT o."Id", 1000000 + n, (ARRAY['DineIn','Takeaway','Delivery'])[1 + n % 3], 'Served', (ARRAY['Cash','Card','QR'])[1 + n % 3], CASE o."CountryCode" WHEN 'NP' THEN 'NPR' ELSE 'INR' END,
      800 + n % 900, 100, 900 + n % 900, t, t, t, 'Guest ' || n % 5000, '98' || lpad((n % 5000)::text, 8, '0'), n % 4 = 0
    FROM generate_series(1, ${ORDERS}) n JOIN platform."Outlets" o ON o."Id" = (SELECT "Id" FROM platform."Outlets" ORDER BY "Id" OFFSET n % 4 LIMIT 1)
    CROSS JOIN LATERAL (SELECT now() - interval '365 days' * (n::float8 / ${ORDERS}) - interval '1 hour' * (n % 10) AS t) x;
    INSERT INTO selling."OrderLines" ("OrderId","MenuItemId","Name","Quantity","UnitPrice")
    SELECT o."Id", m."Id", m."Name", 1 + (o."Number" + k) % 3, 300 FROM selling."Orders" o CROSS JOIN generate_series(1, 2) k
    JOIN menu."MenuItems" m ON m."Id" = 1 + (o."Number" + k * 4) % 9 WHERE o."Number" > 1000000;
    INSERT INTO selling."Payments" ("PublicId","OrderId","OutletId","Method","Amount","Currency","Status","CreatedAt","PaidAt")
    SELECT gen_random_uuid(), "Id", "OutletId", "PaymentMethod", "Total", "Currency", 'Paid', "CreatedAt", "CreatedAt" FROM selling."Orders" WHERE "Number" > 1000000;
    ANALYZE;`);
  console.log(`A year of sales added: ${ORDERS} orders in ${Math.round((Date.now() - began) / 1000)} s.`);
}

// The books are written a moment after each sale. A whole year at once takes about a minute, which no restaurant ever waits for.
while ((await as("hq").post("/api/accounting/post", {})).posted > 0);
sql("ANALYZE"); // PostgreSQL does this by itself within a minute; a year of bookings in one go doesn't wait for it

const today = new Date().toISOString().slice(0, 10), ago = n => new Date(Date.now() - n * 86_400_000).toISOString().slice(0, 10);
const paths = Object.entries((await (await fetch(`${API}/openapi/v1.json`)).json()).paths).filter(([, v]) => v.get).map(([k]) => k);
const fill = (path, id) => path.replace(/\{(\w+)[^}]*\}/g, (_, name) => ({ outletId: d.thamel, code: d.codes.track, country: "NP", month: today.slice(0, 7), date: today, day: today, week: today, token: d.tableQr, sku: d.sku, book: path.includes("tax-books") ? "sales" : d.thamel }[name] ?? id));
const slow = [];
for (const who of ["hq", "thamel.manager"]) {
  const { token } = await signIn(who);
  for (const path of paths) {
    const url = fill(path, 1) + (path.includes("reports") || path.includes("sales") ? `?from=${ago(364)}&to=${today}` : ""), began = performance.now();
    const res = await fetch(API + url, { headers: { authorization: `Bearer ${token}` } });
    await res.arrayBuffer();
    const ms = Math.round(performance.now() - began);
    slow.push({ who, url, ms, status: res.status });
    if (res.status >= 500) failed.push(`${who} GET ${url} answered ${res.status}`);
    if (ms > SLOWEST) failed.push(`${who} GET ${url} took ${ms} ms`);
  }
}
console.log(`\n${slow.length} addresses read with a year of data. The slowest:`);
for (const x of slow.sort((a, b) => b.ms - a.ms).slice(0, 12)) console.log(`${String(x.ms).padStart(6)} ms  ${x.status}  ${x.who}  ${x.url}`);

const times = {}, until = Date.now() + 15_000;
const timed = async (what, work) => { const began = performance.now(); try { return await work(); } catch (e) { failed.push(`${what}: ${e.message}`); } finally { (times[what] ??= []).push(performance.now() - began); } };
const pause = ms => new Promise(r => setTimeout(r, ms * (0.5 + Math.random())));
const guest = as(null), cook = as("thamel.cook"), manager = as("thamel.manager");
async function customer(n) {
  while (Date.now() < until) {
    await timed("menu", () => guest.get(`/api/shop/outlets/${d.thamel}`));
    const lines = [{ menuItemId: d.dish, quantity: 1 }];
    await pause(1000); // still far quicker than anybody chooses
    await timed("bill", () => guest.post(`/api/shop/outlets/${d.thamel}/quote`, { lines }));
    const o = await timed("order", () => guest.post(`/api/shop/outlets/${d.thamel}/orders`, { type: "Pickup", lines, name: `Load ${n}`, phone: `98${String(60_000_000 + Math.floor(Math.random() * 9_999_999))}`, paymentMethod: "Cash", clientOrderId: crypto.randomUUID() }));
    for (let i = 0; o && i < 3; i++) await timed("tracking", () => guest.get(`/api/shop/track/${o.code}`));
  }
}
async function staff() {
  while (Date.now() < until) {
    await timed("kitchen", () => cook.get(`/api/outlets/${d.thamel}/orders?open=true`));
    await timed("dashboard", () => manager.get(`/api/outlets/${d.thamel}/dashboard`));
    await pause(200);
  }
}
await Promise.all([...Array.from({ length: 32 }, (_, n) => customer(n)), ...Array.from({ length: 8 }, staff)]);
console.log("\n40 people at once for 15 seconds:");
for (const [what, t] of Object.entries(times)) {
  t.sort((a, b) => a - b);
  const p95 = Math.round(t[Math.floor(t.length * 0.95)]);
  console.log(`${what.padEnd(10)} ${String(t.length).padStart(6)} times, middle ${Math.round(t[t.length >> 1])} ms, 95 of 100 within ${p95} ms`);
  if (p95 > P95) failed.push(`${what} is slow when busy: ${p95} ms`);
}
const twice = sql(`SELECT count(*) FROM (SELECT 1 FROM selling."Orders" GROUP BY "OutletId", "Number" HAVING count(*) > 1) x`);
if (twice !== "0") failed.push(`${twice} order numbers were given out twice`);
if (failed.length) { console.error(`\nNot good enough:\n${[...new Set(failed)].slice(0, 40).join("\n")}`); process.exit(1); }
console.log("\nQuick enough.");
