"use client";
import { useCallback, useEffect, useState } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Report = {
  from: string; to: string; costInr: number;
  outlets: { outletId: number; outlet: string; currency: string; entries: number; cost: number; costInr: number; unpricedEntries: number }[];
  reasons: { reason: string; entries: number; costInr: number }[];
  items: { ingredientId: number; ingredient: string; unit: string; quantity: number; costInr: number }[];
};

type Counts = {
  missingInr: number; foundInr: number;
  outlets: { outletId: number; outlet: string; currency: string; counts: number; missing: number; found: number; missingInr: number; unpriced: number }[];
  items: { ingredientId: number; ingredient: string; unit: string; quantity: number; costInr: number }[];
};

const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(v).toLocaleString("en-IN")}`;
const REASONS: Record<string, string> = { Expired: "Past its date", Spoiled: "Spoiled", Dropped: "Dropped", Overproduced: "Made too much", Returned: "Sent back", Other: "Other" };

/** What outlets threw away and what it cost, from the waste cooks and managers log on the phone. */
export default function WastePage() {
  // Empty until the first report: the server picks the last 7 days ending on the latest local date in Nepal or India.
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [report, setReport] = useState<Report | null>(null);
  const [counts, setCounts] = useState<Counts | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const load = useCallback(() => {
    const dates = from && to ? `?from=${from}&to=${to}` : "";
    Promise.all([call<Report>(`/api/reports/waste${dates}`), call<Counts>(`/api/reports/stock-counts${dates}`)])
      .then(([r, c]) => { setReport(r); setCounts(c); setMsg(null); if (!from || !to) { setFrom(r.from); setTo(r.to); } })
      .catch(e => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); });
  }, [from, to]);
  useEffect(load, [load]);
  const unpriced = report?.outlets.reduce((a, o) => a + o.unpricedEntries, 0) ?? 0;
  const maxReason = Math.max(1, ...(report?.reasons.map(r => r.costInr) ?? []));

  return (
    <>
      <PageHead title="Waste" sub="What was thrown away or went missing, and what it cost."
        help={<>Logged on the phone&apos;s Stock tab when something is thrown away. Each entry takes the amount off stock and is costed at the lowest supplier price. Missing stock comes from the managers&apos; counts: what the app expected less what was on the shelf. First counts and deliveries that were never entered are left out.</>} />
      <div className="filters">
        <label>From<input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>To<input type="date" value={to} onChange={e => setTo(e.target.value)} /></label>
      </div>
      {msg && <p className="err">{msg}</p>}
      {report && (
        <div className="kpis">
          <div><b>{money(report.costInr)}</b><span>Waste cost</span></div>
          <div><b>{report.outlets.reduce((a, o) => a + o.entries, 0)}</b><span>Entries</span></div>
          {counts && <div><b>{money(counts.missingInr)}</b><span>Missing at stock counts</span></div>}
          {unpriced > 0 && <div><b>{unpriced}</b><span>Not costed: no supplier price</span></div>}
        </div>
      )}
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th className="num">Entries</th><th className="num">Cost</th><th className="num">Cost in INR</th></tr></thead>
          <tbody>
            {report?.outlets.map(o => (
              <tr key={o.outletId}><td>{o.outlet}</td><td className="num">{o.entries}</td><td className="num">{amt(o.cost, o.currency)}</td><td className="num">{money(o.costInr)}</td></tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="two">
        <section>
          <h2>Why</h2>
          {report?.reasons.length === 0 && <p className="sub">Nothing thrown away in these dates.</p>}
          {report?.reasons.map(r => (
            <div key={r.reason} className="bar" title={`${r.entries} entries`}>
              <span>{REASONS[r.reason] ?? r.reason}</span>
              <div className="track"><div className="fill" style={{ width: `${(r.costInr / maxReason) * 100}%` }} /></div>
              <span className="num">{money(r.costInr)}</span>
            </div>
          ))}
        </section>
        <section>
          <h2>Most wasted</h2>
          <table>
            <thead><tr><th>Ingredient</th><th className="num">Amount</th><th className="num">Cost in INR</th></tr></thead>
            <tbody>
              {report?.items.map(i => (
                <tr key={i.ingredientId}><td>{i.ingredient}</td><td className="num">{+i.quantity.toFixed(3)} {i.unit}</td><td className="num">{money(i.costInr)}</td></tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
      <h2>Stock counts</h2>
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th className="num">Counts</th><th className="num">Missing</th><th className="num">Found</th><th className="num">Missing in INR</th></tr></thead>
          <tbody>
            {counts?.outlets.map(o => (
              <tr key={o.outletId}><td>{o.outlet}{o.unpriced > 0 && <small className="muted"> · {o.unpriced} without a supplier price</small>}</td><td className="num">{o.counts}</td>
                <td className="num">{amt(o.missing, o.currency)}</td><td className="num">{amt(o.found, o.currency)}</td><td className="num">{money(o.missingInr)}</td></tr>
            ))}
          </tbody>
        </table>
      </div>
      {counts && counts.items.length > 0 && <section>
        <h2>Most missing</h2>
        <table>
          <thead><tr><th>Ingredient</th><th className="num">Amount</th><th className="num">Cost in INR</th></tr></thead>
          <tbody>
            {counts.items.map(i => (
              <tr key={i.ingredientId}><td>{i.ingredient}</td><td className="num">{+i.quantity.toFixed(3)} {i.unit}</td><td className="num">{money(i.costInr)}</td></tr>
            ))}
          </tbody>
        </table>
      </section>}
    </>
  );
}
