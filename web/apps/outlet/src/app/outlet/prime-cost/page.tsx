"use client";
import { useState } from "react";
import { Empty, Loading, money, PageHead, Pill, useLoad } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Day = { date: string; revenue: number; foodCost: number; waste: number; countDifference: number; labour: number; primePercent: number | null };
type Prime = { currency: string; days: number; revenue: number; foodCost: number; waste: number; countDifference: number; labour: number; prime: number; primePercent: number | null;
  foodPercent: number | null; labourPercent: number | null; band: string; low: number; high: number; unpricedDishes: number; daily: Day[]; note: string };

/** Prime cost: food (recipes plus waste and missing stock) and labour as a share of sales, against the healthy 55 to 65% range. */
export default function PrimeCostPage() {
  const { outletId: id } = useOutletScope();
  const [days, setDays] = useState(7);
  const p = useLoad<Prime>(id ? `/api/outlets/${id}/prime-cost?days=${days}` : null, 60000);
  const v = p.data;
  if (!id || !v) return p.error ? <Empty icon="TriangleAlert" title="Prime cost didn't load">{p.error}</Empty> : <Loading />;
  const cur = v.currency;
  const pct = v.primePercent;
  const tone = v.band === "Healthy" ? "ok" : v.band === "Too high" ? "bad" : "warn";
  const top = Math.max(1, ...v.daily.map(d => Math.max(d.revenue, d.foodCost + d.waste + Math.max(0, d.countDifference) + d.labour)));
  return (
    <>
      <PageHead title="Prime cost" sub="Food plus labour, as a share of sales before tax. Restaurants aim for 55 to 65%.">
        <select className="o-btn" value={days} onChange={e => setDays(Number(e.target.value))} aria-label="Period">
          <option value={1}>Today</option><option value={7}>Last 7 days</option><option value={30}>Last 30 days</option></select>
      </PageHead>
      <section className="o-card pc-hero">
        <div className="pc-gauge" role="img" aria-label={`Prime cost ${pct ?? "–"}% of sales`}>
          <div className="pc-track"><i className="pc-band" style={{ left: `${v.low}%`, width: `${v.high - v.low}%` }} />
            {pct != null && <b className={`pc-needle t-${tone}`} style={{ left: `${Math.min(100, pct)}%` }} />}</div>
          <div className="pc-scale"><span>0%</span><span style={{ left: `${v.low}%` }}>{v.low}%</span><span style={{ left: `${v.high}%` }}>{v.high}%</span><span>100%</span></div>
        </div>
        <div className="pc-big"><b>{pct == null ? "–" : `${pct}%`}</b><Pill tone={tone}>{v.band}</Pill></div>
      </section>
      <div className="o-kpis">
        <div><span>Sales before tax</span><b>{money(v.revenue, cur)}</b></div>
        <div><span>Food cost</span><b>{money(v.foodCost + v.waste + v.countDifference, cur)}</b><small>{v.foodPercent ?? "–"}% · waste {money(v.waste, cur)}{v.countDifference !== 0 && <> · stock {v.countDifference > 0 ? "missing" : "found"} {money(Math.abs(v.countDifference), cur)}</>}</small></div>
        <div><span>Labour</span><b>{money(v.labour, cur)}</b><small>{v.labourPercent ?? "–"}% of sales</small></div>
        <div className={tone === "bad" ? "bad" : tone === "ok" ? "good" : ""}><span>Prime cost</span><b>{money(v.prime, cur)}</b><small>{v.band}</small></div>
      </div>
      <section className="o-card"><div className="o-card-head"><h2>Day by day</h2><p>Grey bar: sales. Stack: food, waste, missing stock and labour.</p></div>
        <div className="pc-bars">{v.daily.map(d => (
          <div key={d.date} className="pc-day" title={`${d.date}: sales ${money(d.revenue, cur)}, prime ${d.primePercent ?? "–"}%`}>
            <div className="pc-cols">
              <i className="pc-rev" style={{ height: `${(d.revenue / top) * 100}%` }} />
              <span className="pc-stack">
                <i className="pc-lab" style={{ height: `${(d.labour / top) * 100}%` }} /><i className="pc-miss" style={{ height: `${(Math.max(0, d.countDifference) / top) * 100}%` }} /><i className="pc-waste" style={{ height: `${(d.waste / top) * 100}%` }} /><i className="pc-food" style={{ height: `${(d.foodCost / top) * 100}%` }} />
              </span>
            </div>
            <small>{new Date(d.date).toLocaleDateString("en-IN", { day: "numeric", month: "short" })}</small>
            <b className={d.primePercent == null ? "" : d.primePercent > v.high ? "bad" : d.primePercent >= v.low ? "ok" : ""}>{d.primePercent == null ? "–" : `${Math.round(d.primePercent)}%`}</b>
          </div>))}</div>
        <div className="pc-legend"><span className="l-rev">Sales</span><span className="l-food">Food</span><span className="l-waste">Waste</span><span className="l-miss">Missing stock</span><span className="l-lab">Labour</span></div>
      </section>
      <p className="sub">{v.note}{v.unpricedDishes > 0 ? ` ${v.unpricedDishes} dish(es) sold have ingredients without a supplier price, so food cost reads a little low.` : ""}</p>
    </>
  );
}
