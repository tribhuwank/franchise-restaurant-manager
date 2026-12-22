"use client";
import { useCallback, useEffect, useState } from "react";
import { Columns } from "@ng/ui/columns";
import { call, download, money, pct, SignedOut, type SalesReport } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

const iso = (d: Date) => d.toISOString().slice(0, 10);
const daysAgo = (n: number) => { const d = new Date(); d.setDate(d.getDate() - n); return iso(d); };
const PRESETS: [string, number][] = [["7 days", 6], ["30 days", 29], ["90 days", 89], ["12 months", 364]];
type Group = "" | "Day" | "Week" | "Month";

function Change({ value, label }: { value: number | null; label: string }) {
  if (value === null) return <span>No sales in the {label} to compare</span>;
  const up = value >= 0;
  return <span className={up ? "up" : "down"}>{up ? "▲" : "▼"} {pct(Math.abs(value))} on the {label}</span>;
}

export default function SalesPage() {
  const [from, setFrom] = useState(daysAgo(29));
  const [to, setTo] = useState(daysAgo(0));
  const [outlet, setOutlet] = useState("");
  const [group, setGroup] = useState<Group>("");
  const [r, setR] = useState<SalesReport | null>(null);
  const [outlets, setOutlets] = useState<{ id: number; name: string }[]>([]);
  const [error, setError] = useState<string | null>(null);

  const query = `from=${from}&to=${to}${outlet ? `&outletId=${outlet}` : ""}`;
  const load = useCallback(() => {
    call<SalesReport>(`/api/reports/sales?${query}${group ? `&groupBy=${group}` : ""}`)
      .then(x => { setR(x); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [query, group]);
  useEffect(load, [load]);
  useEffect(() => { call<{ id: number; name: string }[]>("/api/outlets").then(setOutlets).catch(() => {}); }, []);

  const days = r ? Math.round((Date.parse(r.to) - Date.parse(r.from)) / 86_400_000) + 1 : 0;
  const prevLabel = `previous ${days} day${days === 1 ? "" : "s"}`;
  const busiest = r ? [...r.hours].sort((a, b) => b.orders - a.orders)[0] : null;
  const short = (d: string, g: SalesReport["groupBy"]) => new Date(d + "T00:00:00").toLocaleDateString("en-IN", g === "Month" ? { month: "short", year: "2-digit" } : { day: "numeric", month: "short" });
  const hourLabel = (h: number) => `${(h % 12) || 12}${h < 12 ? "am" : "pm"}`;

  return (
    <>
      <PageHead title="Sales" sub="Net sales across outlets, in Indian rupees."
        help="Each outlet is on its local calendar; Nepal is at 1.6 NPR to 1 INR. Cancelled and unpaid orders are left out, and refunds come off on the day they were made. Hours are each outlet's local time." />
      <div className="filters">
        <div className="seg" role="group" aria-label="Date range">
          {PRESETS.map(([label, n]) => (
            <button key={label} aria-pressed={from === daysAgo(n) && to === daysAgo(0)} onClick={() => { setFrom(daysAgo(n)); setTo(daysAgo(0)); }}>{label}</button>
          ))}
        </div>
        <label>From<input type="date" value={from} max={to} onChange={e => e.target.value && setFrom(e.target.value)} /></label>
        <label>To<input type="date" value={to} min={from} onChange={e => e.target.value && setTo(e.target.value)} /></label>
        <label>Outlet
          <select value={outlet} onChange={e => setOutlet(e.target.value)}>
            <option value="">All outlets</option>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
          </select>
        </label>
        <label>Group by
          <select value={group} onChange={e => setGroup(e.target.value as Group)}>
            <option value="">Automatic</option><option>Day</option><option>Week</option><option>Month</option>
          </select>
        </label>
        <button onClick={() => download(`/api/reports/sales.csv?${query}`, `sales-${from}-to-${to}.csv`).catch(e => setError(e.message))}>Download CSV</button>
      </div>

      {error && <p className="err">{error}</p>}
      {!r ? <p className="sub">Loading…</p> : (
        <>
          <h2>{money(r.totals.netInr)} net sales</h2>
          <p className="sub">
            <Change value={r.netChange} label={prevLabel} />. {r.from} to {r.to}.
          </p>
          <div className="kpis">
            <div><b>{r.totals.orders.toLocaleString("en-IN")}</b><span>Orders</span><small><Change value={r.ordersChange} label={prevLabel} /></small></div>
            <div><b>{money(r.totals.averageTicketInr)}</b><span>Average ticket</span></div>
            <div><b>{money(r.totals.refundsInr)}</b><span>Refunds ({r.totals.grossInr ? pct(r.totals.refundsInr / r.totals.grossInr) : "0%"} of gross)</span></div>
            <div><b>{money(r.totals.taxInr)}</b><span>GST and VAT collected</span></div>
            {busiest && busiest.orders > 0 && <div><b>{hourLabel(busiest.hour)}</b><span>Busiest hour, {busiest.orders} orders</span></div>}
          </div>

          <h2>Net sales by {r.groupBy.toLowerCase()}</h2>
          <Columns title={`Net sales by ${r.groupBy.toLowerCase()}`} format={n => money(n)}
            data={r.periods.map(p => ({ key: p.start, label: short(p.start, r.groupBy), value: p.netInr, tip: `${p.label}: ${money(p.netInr)}, ${p.orders} orders` }))} />

          <h2>Outlets</h2>
          <div className="scroll">
            <table>
              <thead><tr><th>Outlet</th><th className="num">Net</th><th className="num">Of target</th><th className="num">Orders</th><th className="num">Avg ticket</th><th className="num">Refunds</th><th className="num">Net in INR</th></tr></thead>
              <tbody>
                {r.outlets.map(o => (
                  <tr key={o.outletId}>
                    <td>{o.outlet}</td><td className="num">{money(o.net, o.currency)}</td><td className="num">{pct(o.ofTarget)}</td>
                    <td className="num">{o.orders}</td><td className="num">{money(o.averageTicket, o.currency)}</td>
                    <td className="num">{money(o.refunds, o.currency)}</td><td className="num">{money(o.netInr)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="two">
            <section>
              <h2>How customers paid</h2>
              <table>
                <thead><tr><th>Method</th><th>Share</th><th className="num">Amount</th></tr></thead>
                <tbody>
                  {r.paymentMix.map(m => (
                    <tr key={m.method}>
                      <td>{m.method}</td>
                      <td><span className="share" style={{ width: `${m.share * 100}px` }} />{pct(m.share)}</td>
                      <td className="num">{money(m.amountInr)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
            <section>
              <h2>Top items</h2>
              <table>
                <thead><tr><th>Item</th><th className="num">Sold</th><th className="num">Menu value</th></tr></thead>
                <tbody>
                  {r.topItems.map(i => <tr key={i.name}><td>{i.name}</td><td className="num">{i.quantity}</td><td className="num">{money(i.amountInr)}</td></tr>)}
                </tbody>
              </table>
            </section>
          </div>

          <h2 style={{ marginTop: 28 }}>Orders by hour of day</h2>
          <Columns title="Orders by hour of day" height={140} format={n => String(Math.round(n))}
            data={r.hours.map(h => ({ key: String(h.hour), label: hourLabel(h.hour), value: h.orders, tip: `${hourLabel(h.hour)}: ${h.orders} orders, ${money(h.netInr)}` }))} />
        </>
      )}
    </>
  );
}
