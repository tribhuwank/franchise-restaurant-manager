"use client";
import Link from "@ng/ui/link";
import { useEffect, useState } from "react";
import { call, money, pct, SignedOut, type FranchiseDay, type SalesReport } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { useHas } from "@ng/ui/parts";

type Order = { id: number; outletId: number; number: number; type: string; status: string; currency: string; total: number; createdAt: string;
  lines: { name: string; quantity: number }[]; tableName?: string | null; kind?: string };
type Range = 1 | 7 | 30;

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const WHERE: Record<string, string> = { DineIn: "Dine in", Takeaway: "Takeaway", Delivery: "Delivery" };
const STATUS: Record<string, { label: string; tone: string }> = {
  AwaitingPayment: { label: "Awaiting payment", tone: "warn" }, New: { label: "New", tone: "warn" }, Preparing: { label: "Preparing", tone: "info" },
  Ready: { label: "Ready", tone: "ok" }, Served: { label: "Served", tone: "done" }, Cancelled: { label: "Cancelled", tone: "bad" },
};
const ago = (when: string) => {
  const m = Math.max(0, Math.round((Date.now() - Date.parse(when)) / 60000));
  return m < 1 ? "just now" : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : `${Math.round(m / 1440)} d ago`;
};

export default function Today() {
  const has = useHas();
  const [day, setDay] = useState<FranchiseDay | null>(null);
  const [orders, setOrders] = useState<Order[] | null>(null);
  const [range, setRange] = useState<Range>(7);
  const [report, setReport] = useState<SalesReport | null>(null);
  const [updated, setUpdated] = useState<Date | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);

  useEffect(() => {
    const t = setInterval(() => setTick(n => n + 1), 30_000);
    return () => clearInterval(t);
  }, []);

  useEffect(() => {
    let live = true;
    const fail = (e: unknown) => { if (live && !(e instanceof SignedOut)) setError(String((e as Error)?.message ?? e)); };
    call<FranchiseDay>("/api/reports/today").then(async d => {
      if (!live) return;
      setDay(d); setError(null); setUpdated(new Date());
      const lists = await Promise.all(d.outlets.map(o => call<Order[]>(`/api/outlets/${o.outletId}/orders`).catch(() => [] as Order[])));
      if (live) setOrders(lists.flat().filter(o => o.kind !== "TabBill").sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt)));
    }).catch(fail);
    return () => { live = false; };
  }, [tick]);

  const end = day?.date;
  useEffect(() => {
    if (!end) return;
    let live = true;
    // The server's "today" follows the outlets' time zone, so count back from its date rather than this computer's.
    const to = new Date(end + "T00:00:00");
    const from = new Date(to); from.setDate(from.getDate() - (range - 1));
    call<SalesReport>(`/api/reports/sales?from=${iso(from)}&to=${end}`).then(r => { if (live) setReport(r); }).catch(() => { if (live) setReport(null); });
    return () => { live = false; };
  }, [range, tick, end]);

  if (error) return <p className="err">Can&apos;t reach the server: {error}</p>;
  if (!day) return <p className="sub">Loading…</p>;

  // Open orders are live work, whatever day they were taken.
  const count = (...s: string[]) => (orders ?? []).filter(o => s.includes(o.status)).length;
  const ofTarget = day.targetInr ? day.salesInr / day.targetInr : 0;
  const lowStock = day.outlets.reduce((a, o) => a + o.lowStockLines, 0);
  const onShift = day.outlets.reduce((a, o) => a + o.staffOnShift, 0);
  const dishes = [...(report?.topItems ?? [])].sort((a, b) => b.quantity - a.quantity).slice(0, 10);
  const maxDish = Math.max(...dishes.map(d => d.quantity), 1);
  const bestDish = dishes[0]?.name;
  const names = new Map(day.outlets.map(o => [o.outletId, o.outlet]));

  return (
    <div className="dash">
      <div className="dash-head">
        <div>
          <h1>Today&apos;s data</h1>
          <p className="sub">All {day.outlets.length} outlets. Totals in Indian rupees, Nepal converted at 1.6 NPR to 1 INR.</p>
        </div>
        <button type="button" className="small refresh" onClick={() => setTick(n => n + 1)}>
          <Icon name="RefreshCw" size={16} />Updated {updated ? updated.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }) : ""}
        </button>
      </div>

      <section className="stat-row">
        <div className="stat"><i className="dot yellow"><Icon name="Clock" /></i><b>{orders ? count("New", "AwaitingPayment") : "…"}</b><span>Waiting orders</span></div>
        <div className="stat"><i className="dot mint"><Icon name="CookingPot" /></i><b>{orders ? count("Preparing") : "…"}</b><span>In the kitchen</span></div>
        <div className="stat"><i className="dot orange"><Icon name="Utensils" /></i><b>{orders ? count("Ready") : "…"}</b><span>Ready to serve</span></div>
        <div className="stat target">
          <div className="target-top"><h2>Sales target</h2><b>{money(day.salesInr)}<small> / {money(day.targetInr)}</small></b></div>
          <div className="progress" role="progressbar" aria-label="Of today's target" aria-valuenow={Math.round(ofTarget * 100)} aria-valuemin={0} aria-valuemax={100}>
            <i style={{ width: `${Math.min(100, ofTarget * 100)}%` }} />
          </div>
          <div className="target-foot"><span>{pct(ofTarget)} reached</span><span>100%</span></div>
        </div>
      </section>

      <section className="dash-grid">
        <div className="panel">
          <div className="panel-head">
            <div><h2>Most popular dishes</h2><p className="sub">Top 10 by plates sold</p></div>
            <div className="seg compact" role="group" aria-label="Period">
              {([1, 7, 30] as Range[]).map(r => (
                <button key={r} type="button" aria-pressed={range === r} onClick={() => setRange(r)}>{r === 1 ? "Today" : `${r} days`}</button>
              ))}
            </div>
          </div>
          {dishes.length === 0 ? <p className="empty">No dishes sold in this period yet.</p> : (
            <div className="dish-chart">
              {dishes.map(d => (
                <div key={d.name} className={`dish-col${d.name === bestDish ? " top" : ""}`} title={`${d.name}: ${d.quantity} sold, ${money(d.amountInr)}`}>
                  <span className="dish-qty">{d.quantity}</span>
                  <i style={{ height: `${Math.max(6, (d.quantity / maxDish) * 100)}%` }} />
                  <em>{d.name}</em>
                </div>
              ))}
            </div>
          )}
        </div>

        <div className="panel">
          <div className="panel-head"><div><h2>Business data</h2><p className="sub">Today, all outlets</p></div></div>
          <div className="tiles">
            <Link href="/sales" className="tile orange"><span>Sales</span><b>{money(day.salesInr)}</b><Icon name="TrendingUp" /></Link>
            <Link href="/sales" className="tile mint"><span>Orders</span><b>{day.orders}</b><Icon name="Receipt" /></Link>
            <Link href="/sales" className="tile salmon"><span>Average bill</span><b>{money(day.orders ? day.salesInr / day.orders : 0)}</b><Icon name="ShoppingCart" /></Link>
            {has("Staff") && <Link href="/payroll" className="tile yellow"><span>Staff on shift</span><b>{onShift}</b><Icon name="Users" /></Link>}
          </div>
        </div>
      </section>

      <section className="panel">
        <div className="panel-head"><div><h2>Outlets</h2>{has("Stock") && <p className="sub">{lowStock ? `${lowStock} low stock lines across outlets` : "Stock is fine everywhere"}</p>}</div></div>
        <div className="outlet-cards">
          {day.outlets.map(o => {
            const share = o.target ? o.sales / o.target : 0;
            const tone = share >= 1 ? "ok" : share >= 0.6 ? "info" : "warn";
            return (
              <div key={o.outletId} className="outlet-card">
                <div className="oc-top"><b>{o.outlet}</b><span className={`badge ${tone}`}>{share >= 1 ? "Target hit" : share >= 0.6 ? "On pace" : "Behind"}</span></div>
                <p className="sub">{o.countryCode === "NP" ? "Nepal" : "India"} · {o.orders} orders{has("Staff") && ` · ${o.staffOnShift} on shift`}</p>
                <div className="oc-money"><b>{money(o.sales, o.currency)}</b><span>{pct(share)} of {money(o.target, o.currency)}</span></div>
                <div className="progress thin"><i style={{ width: `${Math.min(100, share * 100)}%` }} /></div>
                {has("Stock") && o.lowStockLines > 0 && <p className="oc-warn"><Icon name="TriangleAlert" size={14} />{o.lowStockLines} low stock</p>}
              </div>
            );
          })}
        </div>
      </section>

      <section className="panel">
        <div className="panel-head"><div><h2>Recent activity</h2><p className="sub">Latest orders from every outlet</p></div></div>
        {!orders ? <p className="sub">Loading…</p> : orders.length === 0 ? <p className="empty">No orders yet.</p> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Order</th><th>Outlet</th><th>Items</th><th>Where</th><th className="num">Total</th><th>Status</th><th>When</th></tr></thead>
              <tbody>
                {orders.slice(0, 8).map(o => {
                  const s = STATUS[o.status] ?? { label: o.status, tone: "done" };
                  const items = o.lines.map(l => `${l.quantity}× ${l.name}`).join(", ");
                  return (
                    <tr key={`${o.outletId}-${o.id}`}>
                      <td><b>#{o.number}</b></td>
                      <td>{names.get(o.outletId)}</td>
                      <td className="clip" title={items}>{items}</td>
                      <td>{o.tableName ?? WHERE[o.type] ?? o.type}</td>
                      <td className="num">{money(o.total, o.currency)}</td>
                      <td><span className={`badge ${s.tone}`}>{s.label}</span></td>
                      <td className="sub nowrap">{ago(o.createdAt)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
