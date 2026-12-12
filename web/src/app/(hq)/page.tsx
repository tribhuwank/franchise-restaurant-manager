"use client";
import { useEffect, useState } from "react";
import { call, money, pct, SignedOut, type FranchiseDay } from "@/lib/api";

export default function Today() {
  const [day, setDay] = useState<FranchiseDay | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const load = () => call<FranchiseDay>("/api/reports/today").then(d => { setDay(d); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
    load();
    const t = setInterval(load, 30_000);
    return () => clearInterval(t);
  }, []);

  if (error) return <p className="err">Can&apos;t reach the API: {error}</p>;
  if (!day) return <p className="sub">Loading…</p>;

  const behind = day.outlets.filter(o => o.sales < o.target * 0.6);
  const max = Math.max(...day.outlets.map(o => Math.max(o.salesInr, o.targetInr)), 1) * 1.05;
  return (
    <>
      <h1>{behind.length ? `${behind.length} of ${day.outlets.length} outlets are under 60% of today's target` : `All ${day.outlets.length} outlets are on pace today`}</h1>
      <p className="sub">Totals in Indian rupees. Nepal is converted at the fixed rate of 1.6 NPR to 1 INR. Refreshes every 30 seconds.</p>
      <div className="kpis">
        <div><b>{money(day.salesInr)}</b><span>Sales today, target {money(day.targetInr)}</span></div>
        <div><b>{day.orders}</b><span>Orders</span></div>
        <div><b>{money(day.orders ? day.salesInr / day.orders : 0)}</b><span>Average ticket</span></div>
        <div><b>{day.outlets.reduce((a, o) => a + o.lowStockLines, 0)}</b><span>Low stock lines</span></div>
        <div><b>{day.outlets.reduce((a, o) => a + o.staffOnShift, 0)}</b><span>Staff on shift</span></div>
      </div>
      <h2>Sales today by outlet</h2>
      {day.outlets.map(o => (
        <div className="bar" key={o.outletId}>
          <span>{o.outlet}</span>
          <div className="track" title={`Target ${money(o.target, o.currency)}`}>
            <div className={`fill${o.sales >= o.target ? " hit" : ""}`} style={{ width: `${(o.salesInr / max) * 100}%` }} />
            <div className="tick" style={{ left: `${(o.targetInr / max) * 100}%` }} />
          </div>
          <span className="num">{money(o.sales, o.currency)}</span>
        </div>
      ))}
      <h2 style={{ marginTop: 28 }}>Outlets</h2>
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th>Country</th><th className="num">Sales</th><th className="num">Of target</th><th className="num">Orders</th><th className="num">Low stock</th><th className="num">On shift</th></tr></thead>
          <tbody>
            {day.outlets.map(o => (
              <tr key={o.outletId}>
                <td>{o.outlet}</td><td>{o.countryCode === "NP" ? "Nepal" : "India"}</td>
                <td className="num">{money(o.sales, o.currency)}</td><td className="num">{pct(o.sales / o.target)}</td>
                <td className="num">{o.orders}</td><td className="num">{o.lowStockLines}</td><td className="num">{o.staffOnShift}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
