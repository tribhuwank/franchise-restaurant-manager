"use client";
import { useState } from "react";
import { Empty, Loading, money2, PageHead, Pill, Tabs, useLoad } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Dish = { id: number; name: string; category: string; sold: number; price: number; netPrice: number; plateCost: number; profit: number; foodCostPercent: number | null;
  totalProfit: number; popularity: number; class: "Star" | "Plowhorse" | "Puzzle" | "Dog"; costComplete: boolean; spiked: string[]; advice: string };
type View = { currency: string; days: number; averageProfit: number; popularityLine: number; dishes: Dish[] };

const CLASSES = ["All", "Star", "Workhorse", "Puzzle", "Weak"] as const;
const KEY: Record<string, Dish["class"]> = { Star: "Star", Workhorse: "Plowhorse", Puzzle: "Puzzle", Weak: "Dog" };
const LABEL: Record<Dish["class"], string> = { Star: "Star: popular and profitable", Plowhorse: "Workhorse: popular, low profit", Puzzle: "Puzzle: profitable, rarely ordered", Dog: "Weak: low on both" };
const TONE: Record<Dish["class"], "ok" | "warn" | "info" | "bad"> = { Star: "ok", Plowhorse: "warn", Puzzle: "info", Dog: "bad" };

/** Menu engineering: what each dish earns per plate (price before tax less its recipe cost, sub-recipes included) against how often it sells. */
export default function MenuProfitPage() {
  const { outletId: id } = useOutletScope();
  const [days, setDays] = useState(28);
  const view = useLoad<View>(id ? `/api/outlets/${id}/menu-engineering?days=${days}` : null);
  const [cls, setCls] = useState<(typeof CLASSES)[number]>("All");
  const v = view.data;
  if (!id || !v) return view.error ? <Empty icon="TriangleAlert" title="Menu profit didn't load">{view.error}</Empty> : <Loading />;
  const cur = v.currency;
  const counts = Object.fromEntries(CLASSES.slice(1).map(c => [c, v.dishes.filter(d => d.class === KEY[c]).length]));
  const max = Math.max(1, ...v.dishes.map(d => d.popularity));
  const maxProfit = Math.max(1, ...v.dishes.map(d => d.profit));
  return (
    <>
      <PageHead title="Menu profit" sub={`Profit per plate is the price before tax less what the recipe costs at today's cheapest supplier prices. Average profit per plate: ${money2(v.averageProfit, cur)}.`}>
        <select className="o-btn" value={days} onChange={e => setDays(Number(e.target.value))} aria-label="Period">
          <option value={7}>Last 7 days</option><option value={28}>Last 4 weeks</option><option value={90}>Last 3 months</option></select>
      </PageHead>
      <div className="o-grid split">
        <section className="o-card" aria-label="Menu map">
          <div className="o-card-head"><h2>Menu map</h2><p>Right is more popular, up is more profit per plate.</p></div>
          <div className="mp-map">
            <span className="mp-q q1">Puzzles</span><span className="mp-q q2">Stars</span><span className="mp-q q3">Weak</span><span className="mp-q q4">Workhorses</span>
            {v.dishes.map(d => <i key={d.id} className={`mp-dot c-${d.class}`} title={`${d.name}: ${d.sold} sold, ${money2(d.profit, cur)} a plate`}
              style={{ left: `${4 + (d.popularity / max) * 90}%`, bottom: `${4 + (Math.max(0, d.profit) / maxProfit) * 88}%` }} />)}
          </div>
        </section>
        <section className="o-card"><h2>What to do</h2>
          {(["Star", "Workhorse", "Puzzle", "Weak"] as const).map(c => <p key={c} style={{ margin: "10px 0" }}><Pill tone={TONE[KEY[c]]}>{counts[c]}</Pill> <b>{LABEL[KEY[c]]}</b></p>)}
          <p className="sub">Prices rose on {v.dishes.filter(d => d.spiked.length).length} dish(es) this month. Dishes with unpriced ingredients show their cost so far.</p>
        </section>
      </div>
      <Tabs tabs={CLASSES} value={cls} onChange={setCls} label="Class" counts={counts} />
      <section className="o-card"><div className="o-scroll"><table className="o-table">
        <thead><tr><th>Dish</th><th className="num">Sold</th><th className="num">Price</th><th className="num">Plate cost</th><th className="num">Profit / plate</th><th className="num">Food cost</th><th className="num">Profit</th><th>Class</th></tr></thead>
        <tbody>{v.dishes.filter(d => cls === "All" || d.class === KEY[cls]).map(d => (
          <tr key={d.id}>
            <td><b>{d.name}</b><small>{d.advice}</small>{d.spiked.length > 0 && <small style={{ color: "var(--bad)", fontWeight: 700 }}>Price rise: {d.spiked.join(", ")}</small>}</td>
            <td className="num">{d.sold}</td><td className="num">{money2(d.price, cur)}</td>
            <td className="num">{money2(d.plateCost, cur)}{!d.costComplete && <small>incomplete</small>}</td>
            <td className="num">{money2(d.profit, cur)}</td>
            <td className="num">{d.foodCostPercent == null ? "–" : <Pill tone={d.foodCostPercent <= 30 ? "ok" : d.foodCostPercent <= 38 ? "warn" : "bad"}>{d.foodCostPercent}%</Pill>}</td>
            <td className="num">{money2(d.totalProfit, cur)}</td>
            <td><Pill tone={TONE[d.class]}>{d.class === "Plowhorse" ? "Workhorse" : d.class === "Dog" ? "Weak" : d.class}</Pill></td>
          </tr>))}</tbody></table></div></section>
    </>
  );
}
