"use client";
import { Fragment, useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { dayLabel, Empty, Loading, money, PageHead, Pill, Sheet, Tabs, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Hour = { hour: number; orders: number; staff: number; flag: string | null };
type Day = { date: string; day: string; forecast: number | null; actual: number | null; hours: number; cost: number; labourPercent: number | null;
  suggestedHours: number | null; verdict: string; byHour: Hour[] };
type Plan = { weekStart: string; weekEnd: string; currency: string; forecast: number; cost: number; labourPercent: number | null; targetLow: number; targetHigh: number;
  averageRate: number; unpublished: number; days: Day[]; tips: string[]; method: string };
type Swap = { id: number; rotaShiftId: number; date: string; start: string; end: string; hours: number; role: string; fromStaffId: number; from: string;
  takenByStaffId: number | null; takenBy: string | null; status: string; note: string | null; createdAt: string; decidedAt: string | null };
type Swaps = { waiting: Swap[]; open: Swap[]; recent: Swap[] };
type Staff = { id: number; name: string; role: string };

const TABS = ["Labour plan", "Shift swaps"] as const;
const hhmm = (t: string) => t.slice(0, 5);
const addDays = (iso: string, n: number) => { const d = new Date(iso + "T00:00:00Z"); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
const tone = (v: string) => v === "On target" ? "ok" : v === "Overstaffed" ? "bad" : v === "Lean" ? "warn" : "mute";

/** Labour against the sales the outlet usually makes, day by day and hour by hour, and the shift swaps waiting for a yes. */
export default function ShiftsPage() {
  const { outletId: id } = useOutletScope();
  const [week, setWeek] = useState<string | null>(null);
  const [tab, setTab] = useState<(typeof TABS)[number]>("Labour plan");
  const [open, setOpen] = useState<string | null>(null);
  const plan = useLoad<Plan>(id ? `/api/outlets/${id}/labour-plan${week ? `?week=${week}` : ""}` : null);
  const swaps = useLoad<Swaps>(id ? `/api/outlets/${id}/swaps` : null, 60000);
  const toast = useToast();
  const [give, setGive] = useState<Swap | null>(null);
  const p = plan.data, s = swaps.data;
  if (!id || !p || !s) return plan.error || swaps.error ? <Empty icon="TriangleAlert" title="Shifts didn't load">{plan.error ?? swaps.error}</Empty> : <Loading />;
  const cur = p.currency;
  const top = Math.max(1, ...p.days.map(d => Math.max(d.forecast ?? 0, d.actual ?? 0)));

  const decide = async (x: Swap, what: "approve" | "decline", staffId?: number) => {
    try {
      const r = await call<{ warnings: string[] } | null>(`/api/outlets/${id}/swaps/${x.id}/${what}`, { method: "POST", body: JSON.stringify(staffId ? { staffId } : {}) });
      toast.show(what === "decline" ? "Swap declined" : r?.warnings?.length ? `Moved. Check: ${r.warnings[0]}` : "Moved on the rota", !!r?.warnings?.length);
      setGive(null); swaps.reload(); plan.reload();
    } catch (e) { toast.fail(e); }
  };

  return (
    <>
      <PageHead title="Shifts & labour" sub={`Rota cost against the sales you usually make. A healthy labour cost is about ${p.targetLow} to ${p.targetHigh}% of sales.`}>
        <button type="button" className="o-btn" onClick={() => setWeek(addDays(p.weekStart, -7))} aria-label="Previous week">‹</button>
        <span className="o-btn" style={{ cursor: "default" }}>{dayLabel(p.weekStart)} – {dayLabel(p.weekEnd)}</span>
        <button type="button" className="o-btn" onClick={() => setWeek(addDays(p.weekStart, 7))} aria-label="Next week">›</button>
      </PageHead>
      <div className="o-kpis">
        <div><span>Sales expected</span><b>{money(p.forecast, cur)}</b><small>before tax, this week</small></div>
        <div><span>Rota cost</span><b>{money(p.cost, cur)}</b><small>average {money(p.averageRate, cur)} an hour</small></div>
        <div className={p.labourPercent == null ? "" : p.labourPercent > p.targetHigh ? "bad" : p.labourPercent >= p.targetLow ? "good" : ""}>
          <span>Labour cost</span><b>{p.labourPercent == null ? "–" : `${p.labourPercent}%`}</b><small>of sales, aim {p.targetLow}–{p.targetHigh}%</small></div>
        <div className={s.waiting.length ? "bad" : ""}><span>Swaps to approve</span><b>{s.waiting.length}</b><small>{s.open.length} offered, nobody yet</small></div>
      </div>
      <Tabs tabs={TABS} value={tab} onChange={setTab} label="Shifts" counts={{ "Shift swaps": s.waiting.length }} />

      {tab === "Labour plan" && <>
        {p.unpublished > 0 && <p className="o-item"><Icon name="TriangleAlert" /> {p.unpublished} shift{p.unpublished > 1 ? "s are" : " is"} not published yet. Staff can&apos;t see or swap them.</p>}
        {p.tips.length > 0 && <div className="o-list">{p.tips.map(t => <div key={t} className="o-item"><Icon name="Sparkles" /><div><b>{t}</b></div></div>)}</div>}
        <section className="o-card"><div className="o-card-head"><h2>Day by day</h2><p>Tap a day to see each hour: orders usually placed against people on the rota.</p></div>
          <div className="o-scroll"><table className="o-table">
            <thead><tr><th>Day</th><th className="num">Sales</th><th className="num">Rota hours</th><th className="num">Cost</th><th className="num">Labour</th><th className="num">Hours sales support</th><th>Verdict</th></tr></thead>
            <tbody>{p.days.map(d => (<Fragment key={d.date}>
              <tr onClick={() => setOpen(open === d.date ? null : d.date)} style={{ cursor: "pointer" }}>
                <td><b>{dayLabel(d.date)}</b></td>
                <td className="num"><span className="lp-bar"><i style={{ width: `${((d.actual ?? d.forecast ?? 0) / top) * 100}%` }} /></span>
                  {d.actual != null ? money(d.actual, cur) : d.forecast != null ? `≈ ${money(d.forecast, cur)}` : "–"}<small>{d.actual != null ? "actual" : "forecast"}</small></td>
                <td className="num">{d.hours}</td>
                <td className="num">{money(d.cost, cur)}</td>
                <td className="num">{d.labourPercent == null ? "–" : `${d.labourPercent}%`}</td>
                <td className="num">{d.suggestedHours ?? "–"}</td>
                <td><Pill tone={tone(d.verdict)}>{d.verdict}</Pill></td>
              </tr>
              {open === d.date && <tr><td colSpan={7}>
                {d.byHour.length === 0 ? <small>No orders or shifts in this day&apos;s history.</small> :
                  <div className="lp-hours">{d.byHour.map(h => (
                    <div key={h.hour} className={h.flag ? "flag" : ""} title={h.flag ?? ""}>
                      <span className="lp-col"><i className="lp-o" style={{ height: `${Math.min(100, h.orders * 8)}%` }} /><i className="lp-s" style={{ height: `${Math.min(100, h.staff * 20)}%` }} /></span>
                      <small>{String(h.hour).padStart(2, "0")}</small><b>{h.staff}</b></div>))}</div>}
                <div className="pc-legend"><span className="l-food">Orders usually</span><span className="l-lab">People on</span></div>
              </td></tr>}
            </Fragment>))}</tbody></table></div></section>
        <p className="sub">{p.method} Plan shifts on the Staff page.</p>
      </>}

      {tab === "Shift swaps" && <>
        {s.waiting.length === 0 && s.open.length === 0 && <Empty icon="Repeat" title="No swaps waiting">Staff offer a shift from the staff app; a colleague takes it and it comes here for your yes.</Empty>}
        {s.waiting.length > 0 && <section className="o-card"><div className="o-card-head"><h2>Waiting for you</h2><p>Approving moves the shift on the rota.</p></div>
          <div className="o-list">{s.waiting.map(x => (
            <div key={x.id} className="o-item"><Icon name="Repeat" />
              <div><b>{x.takenBy} takes {x.from}&apos;s shift</b><small>{dayLabel(x.date)} {hhmm(x.start)}–{hhmm(x.end)} · {x.hours} h · {x.role}{x.note ? ` · “${x.note}”` : ""}</small></div>
              <button type="button" className="o-btn small" onClick={() => decide(x, "decline")}>Decline</button>
              <button type="button" className="o-btn primary small" onClick={() => decide(x, "approve")}>Approve</button></div>))}</div></section>}
        {s.open.length > 0 && <section className="o-card"><div className="o-card-head"><h2>Offered, nobody yet</h2><p>Give it to someone yourself, or wait for a colleague to take it.</p></div>
          <div className="o-list">{s.open.map(x => (
            <div key={x.id} className="o-item"><Icon name="Clock" />
              <div><b>{x.from} can&apos;t do {dayLabel(x.date)} {hhmm(x.start)}–{hhmm(x.end)}</b><small>{x.hours} h · {x.role}{x.note ? ` · “${x.note}”` : ""}</small></div>
              <button type="button" className="o-btn small" onClick={() => decide(x, "decline")}>Decline</button>
              <button type="button" className="o-btn primary small" onClick={() => setGive(x)}>Give to…</button></div>))}</div></section>}
        {s.recent.length > 0 && <section className="o-card"><div className="o-card-head"><h2>Last two weeks</h2></div>
          <div className="o-scroll"><table className="o-table"><thead><tr><th>Shift</th><th>From</th><th>To</th><th>Result</th></tr></thead>
            <tbody>{s.recent.map(x => <tr key={x.id}><td>{dayLabel(x.date)} {hhmm(x.start)}–{hhmm(x.end)}</td><td>{x.from}</td><td>{x.takenBy ?? "–"}</td>
              <td><Pill tone={x.status === "Approved" ? "ok" : "mute"}>{x.status}</Pill></td></tr>)}</tbody></table></div></section>}
      </>}
      {give && <GiveSheet swap={give} outletId={id} onClose={() => setGive(null)} onPick={sid => decide(give, "approve", sid)} />}
      {toast.node}
    </>
  );
}

function GiveSheet({ swap, outletId, onClose, onPick }: { swap: Swap; outletId: number; onClose: () => void; onPick: (staffId: number) => void }) {
  const staff = useLoad<Staff[]>(`/api/outlets/${outletId}/staff`);
  return (
    <Sheet title={`Give ${dayLabel(swap.date)} ${hhmm(swap.start)}–${hhmm(swap.end)} to`} onClose={onClose}>
      {!staff.data ? <Loading /> : <div className="o-list">{staff.data.filter(x => x.id !== swap.fromStaffId).map(x => (
        <button type="button" key={x.id} className="o-item" onClick={() => onPick(x.id)}><Icon name="Users" /><div><b>{x.name}</b><small>{x.role}{x.role !== swap.role ? " · different role" : ""}</small></div></button>))}</div>}
    </Sheet>
  );
}
