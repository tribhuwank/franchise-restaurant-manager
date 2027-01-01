"use client";
import { Fragment, useCallback, useEffect, useState } from "react";
import { Columns } from "@ng/ui/columns";
import { call, money, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { useHas } from "@ng/ui/parts";

type Forecast = { date: string; weekday: string; sales: number | null; salesInr: number | null; orders: number | null; low: number | null; high: number | null; weeks: number };
type OutletRow = { outletId: number; outlet: string; countryCode: string; currency: string; sales: number; salesInr: number; orders: number; averageTicketInr: number;
  change: number | null; rating: number | null; ratings: number; bestDish: string | null; busiestTime: string | null; forecast: Forecast[]; nextWeekInr: number | null;
  prepFor: string; prep: { menuItemId: number; name: string; quantity: number }[] };
type Dish = { menuItemId: number; name: string; category: string; quantity: number; salesInr: number; marginInr: number | null; foodShare: number | null; overTarget: boolean };
type Insights = { from: string; to: string; days: number; salesInr: number; change: number | null; orders: number; nextWeekInr: number | null;
  outlets: OutletRow[]; best: Dish[]; worst: Dish[]; lowMargin: Dish[]; heat: number[][]; method: string };

const DAYS = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
const HOURS = Array.from({ length: 24 }, (_, h) => h);
const hourLabel = (h: number) => (h === 0 ? "12a" : h < 12 ? `${h}a` : h === 12 ? "12p" : `${h - 12}p`);
const change = (v: number | null) => v === null ? <span className="muted">no earlier sales</span>
  : <span className={v >= 0 ? "up" : "down"}>{v >= 0 ? "▲" : "▼"} {Math.abs(Math.round(v * 100))}% vs the period before</span>;
const localMoney = (n: number | null, cur: string) => n === null ? "—" : new Intl.NumberFormat("en-IN", { style: "currency", currency: cur, maximumFractionDigits: 0 }).format(n);

/** The owner's view: how each outlet is doing, which dishes earn and which don't, when it's busy, and what the next week looks like. */
export default function InsightsPage() {
  const has = useHas(), costed = has("Stock"), rated = has("Regulars");
  const [days, setDays] = useState(28);
  const [d, setD] = useState<Insights | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => {
    call<Insights>(`/api/insights?days=${days}`).then(x => { setD(x); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [days]);
  useEffect(load, [load]);

  const heatMax = d ? Math.max(1, ...d.heat.flat()) : 1;
  const firstHour = d ? Math.min(...HOURS.filter(h => d.heat.some(r => r[h] > 0)), 9) : 9;
  const lastHour = d ? Math.max(...HOURS.filter(h => d.heat.some(r => r[h] > 0)), 22) : 22;
  const shown = HOURS.filter(h => h >= firstHour && h <= lastHour);
  const week = d ? d.outlets[0]?.forecast.map((f, i) => ({ key: f.date, label: f.weekday,
    value: d.outlets.reduce((a, o) => a + (o.forecast[i]?.salesInr ?? 0), 0),
    tip: `${f.weekday} ${f.date}: about ${money(d.outlets.reduce((a, o) => a + (o.forecast[i]?.salesInr ?? 0), 0))}` })) ?? [] : [];

  return (
    <>
      <PageHead title="Owner dashboard" sub={<>The last {days} days to yesterday, every outlet in rupees (NPR at 1.6 to the rupee), with a forecast for the next seven days.</>} />
      <div className="filters">
        <label>Period
          <select value={days} onChange={e => setDays(Number(e.target.value))}>
            {[7, 28, 56, 91].map(n => <option key={n} value={n}>Last {n} days</option>)}
          </select>
        </label>
      </div>
      {error && <p className="err" role="alert">{error}</p>}
      {d && <>
        <div className="kpis">
          <div><b>{money(d.salesInr)}</b><span>Sales</span><small>{change(d.change)}</small></div>
          <div><b>{d.orders.toLocaleString("en-IN")}</b><span>Orders</span></div>
          <div><b>{d.orders ? money(d.salesInr / d.orders) : "—"}</b><span>Average ticket</span></div>
          <div><b>{d.nextWeekInr === null ? "—" : money(d.nextWeekInr)}</b><span>Forecast, next 7 days</span></div>
        </div>

        <h2>Outlets side by side</h2>
        <div className="scroll"><table>
          <thead><tr><th>Outlet</th><th className="num">Sales</th><th>Change</th><th className="num">Orders</th><th className="num">Avg ticket</th>{rated && <th className="num">Food rating</th>}<th>Top dish</th><th>Busiest</th><th className="num">Next 7 days</th></tr></thead>
          <tbody>{d.outlets.map(o => (
            <tr key={o.outletId}>
              <td><b>{o.outlet}</b></td>
              <td className="num">{localMoney(o.sales, o.currency)}</td>
              <td>{o.change === null ? "—" : <span className={o.change >= 0 ? "up" : "down"}>{o.change >= 0 ? "▲" : "▼"} {Math.abs(Math.round(o.change * 100))}%</span>}</td>
              <td className="num">{o.orders}</td>
              <td className="num">{money(o.averageTicketInr)}</td>
              {rated && <td className="num">{o.rating === null ? "—" : `${o.rating} ★ (${o.ratings})`}</td>}
              <td>{o.bestDish ?? "—"}</td>
              <td>{o.busiestTime ?? "—"}</td>
              <td className="num">{o.nextWeekInr === null ? "—" : money(o.nextWeekInr)}</td>
            </tr>
          ))}</tbody>
        </table></div>

        {week.length > 0 && week.some(w => w.value > 0) && <>
          <h2>Forecast: the next seven days</h2>
          <Columns title="Forecast sales, all outlets" height={180} format={n => money(n)} data={week} />
          <p className="muted">{d.method} New outlets need a few weeks of sales before this means much.</p>
        </>}

        <h2>When it&apos;s busy</h2>
        <div className="scroll">
          <div className="heat" style={{ gridTemplateColumns: `3em repeat(${shown.length}, minmax(22px, 1fr))` }} role="group" aria-label="Orders by weekday and hour">
            <span />{shown.map(h => <span key={h} className="heat-h">{h % 2 === 0 ? hourLabel(h) : ""}</span>)}
            {DAYS.map((day, i) => (
              <Fragment key={day}>
                <span className="heat-d">{day}</span>
                {shown.map(h => {
                  const v = d.heat[i][h];
                  return <span key={h} className="heat-c" role="img" title={`${day} ${hourLabel(h)}: ${v} orders`} aria-label={`${day} ${hourLabel(h)}: ${v} orders`}
                    style={{ background: v === 0 ? "var(--soft)" : `color-mix(in srgb, var(--red) ${Math.round(20 + 80 * v / heatMax)}%, var(--soft))` }} />;
                })}
              </Fragment>
            ))}
          </div>
        </div>
        <p className="muted">Darker is busier, up to {heatMax} orders in one hour of the week. Use it to plan staff and prep.</p>

        <div className="two">
          <section>
            <h2>Best sellers</h2>
            <DishTable rows={d.best} costed={costed} empty="No sales yet." />
            {costed && <p className="muted">&ldquo;—&rdquo; under food cost or earnings means some ingredient prices are still missing in Suppliers.</p>}
          </section>
          <section>
            <h2>Slowest dishes</h2>
            <DishTable rows={d.worst} costed={costed} empty="No dishes." />
            <p className="muted">Think about changing or dropping dishes that stay here.</p>
          </section>
        </div>
        {d.lowMargin.length > 0 && <>
          <h2>Selling, but food costs too much</h2>
          <p className="muted">These dishes cost more than 30% of their price before tax to make. See Recipe costs.</p>
          <DishTable rows={d.lowMargin} costed empty="" />
        </>}

        <h2>What to prep tomorrow</h2>
        <div className="two">
          {d.outlets.map(o => (
            <section key={o.outletId} className="card-lite">
              <b>{o.outlet}</b> <span className="muted">· {o.prepFor}</span>
              {o.prep.length === 0 ? <p className="muted">Not enough sales history yet.</p>
                : <table><tbody>{o.prep.map(p => <tr key={p.menuItemId}><td>{p.name}</td><td className="num">{p.quantity}</td></tr>)}</tbody></table>}
            </section>
          ))}
        </div>
      </>}
    </>
  );
}

function DishTable({ rows, costed, empty }: { rows: Dish[]; costed: boolean; empty: string }) {
  if (rows.length === 0) return <p className="muted">{empty}</p>;
  return (
    <table>
      <thead><tr><th>Dish</th><th className="num">Sold</th><th className="num">Sales</th>{costed && <><th className="num">Food cost</th><th className="num">Earned after food</th></>}</tr></thead>
      <tbody>{rows.map(r => (
        <tr key={r.menuItemId}>
          <td>{r.name} <span className="muted">· {r.category}</span></td>
          <td className="num">{r.quantity}</td>
          <td className="num">{money(r.salesInr)}</td>
          {costed && <><td className={`num ${r.overTarget ? "down" : ""}`}>{r.foodShare === null ? "—" : `${Math.round(r.foodShare * 100)}%`}</td>
          <td className="num">{r.marginInr === null ? "—" : money(r.marginInr)}</td></>}
        </tr>
      ))}</tbody>
    </table>
  );
}
