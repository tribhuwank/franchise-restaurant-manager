"use client";
import { useEffect, useState, type ReactNode } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { useAccount } from "@ng/ui/gate";
import { Icon } from "@ng/ui/icon";
import { useOutlets } from "@ng/ui/outlets";

type Period = "Week" | "Month" | "Days30";
type Day = { day: string; orders: number; net: number };
type Dash = {
  outletId: number; outlet: string; city: string; countryCode: "NP" | "IN"; currency: string; date: string; at: string;
  today: { sales: number; orders: number; averageBill: number; target: number; ofTarget: number };
  period: { period: Period; from: string; to: string; days: number; sales: number; orders: number; averageBill: number; target: number; ofTarget: number;
    change: number | null; ordersChange: number | null; daily: Day[] };
  topDishes: { name: string; quantity: number; amount: number }[];
  paymentMix: { method: string; orders: number; amount: number; share: number }[];
  live: { waiting: number; preparing: number; ready: number; openTables: number; tables: number; covers: number; tableCalls: number; bookingsLeft: number; deliveriesOut: number };
  lowStock: number; stock: { ingredient: string; unit: string; quantity: number; reorderAt: number; par: number; out: boolean }[];
  onShift: { name: string; role: string; since: string }[]; rotaToday: number; notClockedIn: { name: string; role: string; start: string }[];
  royalty: { status: string; outstanding: number; pastDue: number; daysLate: number | null; dueBy: string | null; latestMonth: string | null; latestTotal: number;
    latestNetSales: number; royaltyRate: number; marketingRate: number; franchisee: string | null };
  audit: { date: string | null; name: string | null; score: number | null; previousScore: number | null; criticalFails: number; pass: boolean | null; nextDue: string | null;
    dailyDone: number; dailyTotal: number; openActions: number; overdueActions: number; actions: { text: string; due: string; critical: boolean; overdue: boolean }[] };
  openComplaints: number; overdueComplaints: number;
  complaints: { id: number; name: string; category: string; channel: string; urgent: boolean; status: string; createdAt: string; dueAt: string; overdue: boolean }[];
  rating: { average: number | null; count: number }; equipmentFaults: number; urgentFaults: number;
  tasks: { kind: string; tone: "bad" | "warn"; text: string }[];
};

const PERIODS: { key: Period; label: string; long: string }[] = [
  { key: "Week", label: "This week", long: "this week" }, { key: "Month", label: "Month to date", long: "month to date" }, { key: "Days30", label: "30 days", long: "the last 30 days" },
];
const TASK_ICON: Record<string, string> = { Royalty: "Coins", Audit: "ShieldCheck", Complaint: "MessageSquareWarning", Stock: "Package", Staff: "Users",
  Equipment: "Wrench", Checklist: "ListChecks", Tables: "Armchair" };
const ROYALTY_TONE: Record<string, string> = { Current: "ok", Due: "info", "Past due": "bad" };
const ROLE: Record<string, string> = { ShiftLead: "Shift lead" };

const sym = (cur: string) => (cur === "NPR" ? "Rs" : "₹");
const amount = (n: number, cur: string) => `${sym(cur)} ${Math.round(n).toLocaleString("en-IN")}`;
/** Indian-style short amounts for the big numbers: Rs 4.82 L. */
const short = (n: number, cur: string) => Math.abs(n) >= 1e5 ? `${sym(cur)} ${(n / 1e5).toFixed(2)} L` : amount(n, cur);
const pct = (n: number) => `${Math.round(n * 100)}%`;
const dayName = (iso: string | null) => iso ? new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" }) : "—";
const monthName = (iso: string | null) => iso ? new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { month: "long", year: "numeric" }) : "—";
const clock = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
const ago = (iso: string) => {
  const m = Math.max(0, Math.round((Date.now() - Date.parse(iso)) / 60000));
  return m < 60 ? `${m} min` : m < 1440 ? `${Math.floor(m / 60)} h ${m % 60} min` : `${Math.round(m / 1440)} d`;
};

function Delta({ value, children }: { value: number | null; children?: ReactNode }) {
  if (value === null) return <span className="fo-delta">{children}</span>;
  const tone = value > 0 ? "up" : value < 0 ? "down" : "";
  return (
    <span className="fo-delta">
      <b className={tone}><Icon name={value > 0 ? "ArrowUp" : value < 0 ? "ArrowDown" : "Minus"} size={14} />{value >= 0 ? "+" : "−"}{Math.abs(value * 100).toFixed(1)}%</b> {children}
    </span>
  );
}

/**
 * One outlet's own dashboard. A manager signs in and lands here, locked to their outlet (the server refuses any other);
 * head office can pick any outlet. Money is in the outlet's own currency.
 */
export default function OutletDashboard() {
  const account = useAccount();
  const own = account?.user.role === "Manager" ? account.user.outletId : null;
  const { outlets } = useOutlets();
  // Head office: the outlet in the address (?outlet=3), else the first one.
  const [picked, setPicked] = useState<number | null>(() =>
    typeof window === "undefined" ? null : Number(new URLSearchParams(window.location.search).get("outlet")) || null);
  const [period, setPeriod] = useState<Period>("Days30");
  const [d, setD] = useState<Dash | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);

  const outletId = own ?? picked ?? outlets?.[0]?.id ?? null;

  useEffect(() => {
    const t = setInterval(() => setTick(n => n + 1), 60_000);
    return () => clearInterval(t);
  }, []);

  useEffect(() => {
    if (!outletId) return;
    let live = true;
    call<Dash>(`/api/outlets/${outletId}/dashboard?period=${period}`)
      .then(x => { if (live) { setD(x); setError(null); } })
      .catch(e => { if (live && !(e instanceof SignedOut)) setError(String((e as Error)?.message ?? e)); });
    return () => { live = false; };
  }, [outletId, period, tick]);

  function pick(id: number) {
    setPicked(id); setD(null);
    window.history.replaceState(null, "", `?outlet=${id}`);
  }

  if (account?.user.role === "Manager" && !own) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (error) return <p className="err" role="alert">Can&apos;t load the outlet dashboard: {error}</p>;
  if (!d) return <p className="sub">Loading…</p>;

  const cur = d.currency;
  const label = PERIODS.find(p => p.key === d.period.period)!.long;
  const maxDay = Math.max(1, ...d.period.daily.map(x => x.net));
  const maxDish = Math.max(1, ...d.topDishes.map(x => x.quantity));
  const best = d.period.daily.reduce<Day | null>((a, x) => (!a || x.net > a.net ? x : a), null);
  const showEvery = d.period.days > 14 ? 5 : 1;

  return (
    <div className="dash fo od">
      <div className="dash-head">
        <div>
          {own ? <h1>{d.outlet}</h1> : (
            <label className="od-pick"><span className="sr-only">Outlet</span>
              <select value={outletId ?? ""} onChange={e => pick(Number(e.target.value))}>
                {(outlets ?? []).map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}
              </select>
            </label>
          )}
          <p className="fo-headline">
            {d.city}, {d.countryCode === "NP" ? "Nepal" : "India"}{d.royalty.franchisee && <> <i>·</i> {d.royalty.franchisee}</>} <i>·</i> {new Date(d.date + "T00:00:00").toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long" })}
          </p>
        </div>
        <div className="od-controls">
          <div className="seg compact" role="group" aria-label="Period">
            {PERIODS.map(p => <button key={p.key} type="button" aria-pressed={p.key === period} onClick={() => setPeriod(p.key)}>{p.label}</button>)}
          </div>
          <button type="button" className="small" onClick={() => setTick(n => n + 1)} aria-label="Refresh"><Icon name="RefreshCw" size={16} />{clock(d.at)}</button>
        </div>
      </div>

      <div className="fo-kpis">
        <section className="fo-kpi">
          <h2>Today&apos;s sales</h2>
          <b>{short(d.today.sales, cur)}</b>
          <div className="progress thin" role="progressbar" aria-label="Today against target" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(d.today.ofTarget * 100)}>
            <i style={{ width: `${Math.min(100, d.today.ofTarget * 100)}%` }} />
          </div>
          <span className="fo-delta">{pct(d.today.ofTarget)} of {amount(d.today.target, cur)} target · {d.today.orders} orders</span>
        </section>
        <section className="fo-kpi">
          <h2>Sales, {PERIODS.find(p => p.key === d.period.period)!.label.toLowerCase()}</h2>
          <b>{short(d.period.sales, cur)}</b>
          <Delta value={d.period.change}>{d.period.change === null ? "nothing to compare yet" : `vs the ${d.period.days} days before`}</Delta>
        </section>
        <section className="fo-kpi">
          <h2>Orders</h2>
          <b>{d.period.orders.toLocaleString("en-IN")}</b>
          <Delta value={d.period.ordersChange}>avg bill {amount(d.period.averageBill, cur)}</Delta>
        </section>
        <section className="fo-kpi">
          <h2>Audit score</h2>
          <b className={d.audit.score === null ? "" : d.audit.pass ? "up" : "down"}>{d.audit.score ?? "—"}</b>
          <span className="fo-delta">{d.audit.score === null ? "No audit yet" : <>{d.audit.pass ? "Pass" : "Fail"} · {dayName(d.audit.date)}{d.audit.previousScore !== null && <> · was {d.audit.previousScore}</>}</>}</span>
        </section>
      </div>

      <section className="stat-row od-live" aria-label="Right now">
        <div className="stat"><i className="dot yellow"><Icon name="Clock" /></i><b>{d.live.waiting}</b><span>Waiting orders</span></div>
        <div className="stat"><i className="dot mint"><Icon name="CookingPot" /></i><b>{d.live.preparing}</b><span>In the kitchen</span></div>
        <div className="stat"><i className="dot orange"><Icon name="Utensils" /></i><b>{d.live.ready}</b><span>Ready to serve</span></div>
        <div className="stat"><i className="dot salmon"><Icon name="Armchair" /></i><b>{d.live.openTables}<small>/{d.live.tables}</small></b><span>Tables open · {d.live.covers} guests</span></div>
        <div className="stat"><i className="dot yellow"><Icon name="Users" /></i><b>{d.onShift.length}</b><span>On shift{d.rotaToday ? ` · ${d.rotaToday} on rota` : ""}</span></div>
      </section>

      <div className="fo-grid">
        <div className="fo-main">
          <section className="panel">
            <div className="panel-head">
              <h2 className="fo-cap">Sales by day</h2>
              <span className="fo-note">{best && best.net > 0 ? <>Best day <b>{dayName(best.day)}</b>, {amount(best.net, cur)}</> : `No sales ${label}`}</span>
            </div>
            <div className="od-days" role="img" aria-label={`Sales by day, ${label}`}>
              {d.period.daily.map((x, i) => (
                <div key={x.day} className={`od-day${x.day === d.date ? " today" : ""}`} title={`${dayName(x.day)}: ${amount(x.net, cur)}, ${x.orders} orders`}>
                  <i style={{ height: `${x.net > 0 ? Math.max(3, (x.net / maxDay) * 100) : 0}%` }} />
                  <em>{i % showEvery === 0 || x.day === d.date ? new Date(x.day + "T00:00:00").getDate() : ""}</em>
                </div>
              ))}
            </div>
            <p className="fo-foot">Net of refunds, on {d.countryCode === "NP" ? "Nepal" : "India"} time. Target {amount(d.period.target, cur)} for the period: {pct(d.period.ofTarget)} reached.</p>
          </section>

          <div className="fo-pair">
            <section className="panel">
              <div className="panel-head"><h2 className="fo-cap">Top dishes</h2><span className="fo-note">By plates sold, {label}</span></div>
              {d.topDishes.length === 0 ? <p className="empty">No dishes sold yet.</p> : (
                <div className="od-bars">
                  {d.topDishes.map((x, i) => (
                    <div key={x.name} className={i === 0 ? "top" : undefined}>
                      <span>{x.name}</span><i style={{ width: `${(x.quantity / maxDish) * 100}%` }} /><b>{x.quantity}</b>
                    </div>
                  ))}
                </div>
              )}
            </section>
            <section className="panel">
              <div className="panel-head"><h2 className="fo-cap">How guests paid</h2></div>
              {d.paymentMix.length === 0 ? <p className="empty">No payments yet.</p> : (
                <table className="plain fo-table"><tbody>
                  {d.paymentMix.map(m => (
                    <tr key={m.method}><td><b>{m.method}</b><small>{m.orders} orders</small></td><td className="num">{amount(m.amount, cur)}</td><td className="num muted">{pct(m.share)}</td></tr>
                  ))}
                </tbody></table>
              )}
            </section>
          </div>

          <div className="fo-pair">
            <section className="panel">
              <div className="panel-head"><h2 className="fo-cap">Stock to reorder</h2><span className="fo-note">{d.lowStock ? <><b className="down">{d.lowStock}</b> low</> : "All above reorder point"}</span></div>
              {d.stock.length === 0 ? <p className="fo-foot">Nothing is running low.</p> : (
                <table className="plain fo-table"><tbody>
                  {d.stock.map(s => (
                    <tr key={s.ingredient}>
                      <td><b>{s.ingredient}</b><small>Reorder at {s.reorderAt} {s.unit} · par {s.par}</small></td>
                      <td className={`num ${s.out ? "down" : "warn-text"}`}>{s.out ? "Out" : `${s.quantity} ${s.unit}`}</td>
                    </tr>
                  ))}
                </tbody></table>
              )}
              {d.lowStock > d.stock.length && <p className="fo-foot">{d.lowStock - d.stock.length} more in the app&apos;s Stock screen.</p>}
            </section>
            <section className="panel">
              <div className="panel-head"><h2 className="fo-cap">Staff on shift</h2><span className="fo-note">{d.onShift.length} clocked in</span></div>
              {d.onShift.length === 0 && d.notClockedIn.length === 0 ? <p className="fo-foot">Nobody is clocked in.</p> : (
                <table className="plain fo-table"><tbody>
                  {d.onShift.map((s, i) => (
                    <tr key={`in-${i}`}><td><b>{s.name}</b><small>{ROLE[s.role] ?? s.role}</small></td><td className="num muted">since {clock(s.since)}<small>{ago(s.since)}</small></td></tr>
                  ))}
                  {d.notClockedIn.map((s, i) => (
                    <tr key={`gap-${i}`}><td><b>{s.name}</b><small>{ROLE[s.role] ?? s.role}</small></td><td className="num warn-text">Not in<small>rota from {s.start.slice(0, 5)}</small></td></tr>
                  ))}
                </tbody></table>
              )}
            </section>
          </div>
        </div>

        <aside className="fo-rail">
          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">To do</h2>{d.tasks.length > 0 && <span className="fo-count">{d.tasks.length}</span>}</div>
            {d.tasks.length === 0 ? <p className="empty">All clear. 🎉</p> : (
              <ul className="fo-work">
                {d.tasks.map((t, i) => <li key={i} className={t.tone}><Icon name={TASK_ICON[t.kind] ?? "Flag"} size={16} /><span>{t.text}</span></li>)}
              </ul>
            )}
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Royalties to head office</h2><span className={`badge ${ROYALTY_TONE[d.royalty.status] ?? ""}`}>{d.royalty.status}</span></div>
            <div className="fo-mini">
              <div><b className={d.royalty.pastDue > 0 ? "down" : ""}>{amount(d.royalty.outstanding, cur)}</b><span>{d.royalty.pastDue > 0 ? `${d.royalty.daysLate} days late` : d.royalty.dueBy ? `Pay by ${dayName(d.royalty.dueBy)}` : "Outstanding"}</span></div>
              <div><b>{amount(d.royalty.latestTotal, cur)}</b><span>{d.royalty.latestMonth ? `Latest bill, ${monthName(d.royalty.latestMonth)}` : "No bill yet"}</span></div>
            </div>
            <p className="fo-foot">{d.royalty.royaltyRate > 0 ? `${(d.royalty.royaltyRate * 100).toFixed(1)}% royalty + ${(d.royalty.marketingRate * 100).toFixed(1)}% marketing fund on net sales. ` : ""}Bills are due 15 days after head office issues them.</p>
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Audit &amp; checklists</h2>{d.audit.pass !== null && <span className={`badge ${d.audit.pass ? "ok" : "bad"}`}>{d.audit.pass ? "Pass" : "Fail"}</span>}</div>
            <div className="fo-mini">
              <div><b>{d.audit.dailyDone}/{d.audit.dailyTotal}</b><span>Checklists today</span></div>
              <div><b className={d.audit.overdueActions ? "down" : ""}>{d.audit.openActions}</b><span>{d.audit.overdueActions ? `fixes, ${d.audit.overdueActions} overdue` : "fixes to do"}</span></div>
            </div>
            {d.audit.actions.length > 0 && (
              <ul className="od-list">{d.audit.actions.map((a, i) => <li key={i} className={a.overdue ? "down" : undefined}>{a.critical && <b>Critical: </b>}{a.text}<small>by {dayName(a.due)}</small></li>)}</ul>
            )}
            <p className="fo-foot">{d.audit.name ? `${d.audit.name}, ${dayName(d.audit.date)}. Next due by ${dayName(d.audit.nextDue)}. Pass mark 80, no critical fails.` : "No audit yet. Pass mark 80, no critical fails."}</p>
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Customers</h2><Icon name="Star" size={18} /></div>
            <div className="fo-mini">
              <div><b>{d.rating.average?.toFixed(1) ?? "—"}</b><span>Food rating, {d.rating.count} reviews</span></div>
              <div><b className={d.overdueComplaints ? "down" : ""}>{d.openComplaints}</b><span>Open complaints{d.overdueComplaints ? `, ${d.overdueComplaints} late` : ""}</span></div>
            </div>
            {d.complaints.length > 0 && (
              <ul className="od-list">{d.complaints.map(x => <li key={x.id} className={x.overdue ? "down" : undefined}>{x.urgent && <b>Urgent: </b>}{x.name}, {x.category.toLowerCase()}<small>{x.channel} · {x.overdue ? "past reply target" : `reply by ${clock(x.dueAt)} ${dayName(x.dueAt.slice(0, 10))}`}</small></li>)}</ul>
            )}
            {d.equipmentFaults > 0 && <p className="oc-warn"><Icon name="Wrench" size={14} />{d.equipmentFaults} equipment breakdown{d.equipmentFaults === 1 ? "" : "s"} open{d.urgentFaults ? `, ${d.urgentFaults} urgent` : ""}</p>}
          </section>
        </aside>
      </div>
    </div>
  );
}
