"use client";
import { useState } from "react";
import NextLink from "next/link";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, PageHead, Pill, Sheet, time, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Item = { index: number; text: string; photo: boolean; critical: boolean; ok: boolean | null; note: string | null; by: string | null; at: string | null };
type Template = { id: number; name: string; kind: string; items: { text: string; critical: boolean }[] };
type Summary = { id: number; templateId: number; name: string; completedAt: string | null; score: number | null; criticalFails: number; answered: number; total: number };
type Run = Summary & { items: Item[]; startedBy: string };
type Action = { id: number; text: string; note: string | null; critical: boolean; due: string; overdue: boolean; status: string };
type Ops = { date: string; daily: { template: Template; run: Summary | null }[]; actions: Action[] };
type Day = { currency: string; bills: number; sales: number; discounts: number; refunds: number; voids: number; voidAmount: number; waiting: number; methods: { method: string; count: number; amount: number }[] };
type Till = { open: { openedAt: string; expectedCash: number; currency: string } | null; recent: { closedAt: string; countedCash: number; difference: number; currency: string }[] };
type Live = { live: { waiting: number; preparing: number; ready: number; openTables: number; deliveriesOut: number } };

/** The shift's routine: opening and closing checklists, fixes still to do, and the day-close check before locking up. */
export default function DailyPage() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const ops = useLoad<Ops>(id ? `/api/outlets/${id}/ops` : null);
  const toast = useToast();
  const [run, setRun] = useState<Run | null>(null);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (!ops.data) return ops.error ? <p className="err">{ops.error}</p> : <Loading what="Loading today's routine" />;

  const d = ops.data;
  const done = d.daily.filter(x => x.run?.completedAt).length;
  const open = async (x: Ops["daily"][number]) => {
    try {
      const r = x.run ? await call<Run>(`/api/outlets/${id}/ops/runs/${x.run.id}`)
        : await call<Run>(`/api/outlets/${id}/ops/runs`, { method: "POST", body: JSON.stringify({ templateId: x.template.id }) });
      setRun(r);
    } catch (e) { toast.fail(e); }
  };
  const fix = (a: Action) => call(`/api/outlets/${id}/ops/actions/${a.id}/done`, { method: "POST", body: JSON.stringify({ note: null }) })
    .then(() => { toast.show("Marked as fixed"); ops.reload(); }).catch(toast.fail);

  return (
    <>
      <PageHead title="Daily routine" sub="Work through the checklists as the day goes. Head office sees what's done.">
        <span className="o-pill info">{done} of {d.daily.length} done today</span>
      </PageHead>
      <div className="o-progress"><em style={{ width: `${d.daily.length ? Math.round(100 * done / d.daily.length) : 0}%` }} /></div>
      <div className={`o-grid${scope.manager ? " split" : ""}`}>
        <div className="o-grid">
          <section className="o-card">
            <div className="o-card-head"><h2>Today&apos;s checklists</h2></div>
            {d.daily.length === 0 ? <Empty icon="ListChecks" title="No daily checklists">Head office sets them up on the Operations page.</Empty> : (
              <div className="o-list">
                {d.daily.map(x => {
                  const r = x.run;
                  return (
                    <button key={x.template.id} type="button" className="o-item" style={{ font: "inherit", textAlign: "left", cursor: "pointer" }} onClick={() => open(x)}>
                      <span className="o-avatar"><Icon name={r?.completedAt ? "Check" : /clos/i.test(x.template.name) ? "Moon" : /open/i.test(x.template.name) ? "Sunrise" : "ClipboardCheck"} size={18} /></span>
                      <div><b>{x.template.name}</b><small>{r ? `${r.answered} of ${r.total} checked${r.completedAt ? ` · done at ${time(r.completedAt)}` : ""}` : `${x.template.items.length} checks · not started`}</small>
                        {r && !r.completedAt && <div className="o-progress" style={{ marginTop: 6 }}><em style={{ width: `${Math.round(100 * r.answered / Math.max(1, r.total))}%` }} /></div>}</div>
                      {r?.completedAt ? (r.criticalFails ? <Pill tone="bad">{r.criticalFails} critical</Pill> : <Pill tone="ok">Done</Pill>) : <span className="o-btn small">{r ? "Carry on" : "Start"}</span>}
                    </button>
                  );
                })}
              </div>
            )}
          </section>
          <section className="o-card">
            <div className="o-card-head"><div><h2>Fixes to do</h2><p>From failed checks and audits.</p></div></div>
            {d.actions.filter(a => a.status !== "Done").length === 0 ? <Empty icon="Check" title="Nothing to fix" /> : (
              <div className="o-list">{d.actions.filter(a => a.status !== "Done").map(a => (
                <div key={a.id} className={`o-item${a.overdue ? " urgent" : ""}`}>
                  <div><b>{a.text}</b><small>{a.note ?? ""} · due {a.due}{a.critical ? " · critical" : ""}</small></div>
                  <button type="button" className="o-btn small" onClick={() => fix(a)}>Fixed</button>
                </div>
              ))}</div>
            )}
          </section>
        </div>
        {id && scope.manager && <DayClose outletId={id} checklistsLeft={d.daily.length - done} />}
      </div>
      {run && id && <RunSheet outletId={id} run={run} onClose={() => { setRun(null); ops.reload(); }} toast={toast} />}
      {toast.node}
    </>
  );
}

function RunSheet({ outletId, run: first, onClose, toast }: { outletId: number; run: Run; onClose: () => void; toast: ReturnType<typeof useToast> }) {
  const [run, setRun] = useState(first);
  const answer = (it: Item, ok: boolean | null, note?: string) =>
    call<Run>(`/api/outlets/${outletId}/ops/runs/${run.id}/items/${it.index}`, { method: "PUT", body: JSON.stringify({ ok, note: note ?? it.note }) }).then(setRun).catch(toast.fail);
  const finish = () => call(`/api/outlets/${outletId}/ops/runs/${run.id}/complete`, { method: "POST" }).then(() => { toast.show(`${run.name} done`); onClose(); }).catch(toast.fail);
  const left = run.items.filter(i => i.ok === null).length;
  return (
    <Sheet title={run.name} onClose={onClose} wide>
      <p className="sub" style={{ margin: 0 }}>{run.completedAt ? `Finished at ${time(run.completedAt)}.` : `${left} checks left. Tap Yes or No for each; add a note when something is wrong.`}</p>
      <div className="o-steps">
        {run.items.map(it => (
          <div key={it.index} className={`o-check${it.ok === true ? " ok" : it.ok === false ? " no" : ""}`}>
            <div>
              <b>{it.text}</b>{it.critical && <> <Pill tone="bad">critical</Pill></>}
              {it.ok === false && !run.completedAt && <input className="o-input" style={{ marginTop: 8 }} defaultValue={it.note ?? ""} placeholder="What's wrong?" onBlur={e => e.target.value !== (it.note ?? "") && answer(it, false, e.target.value)} />}
              {it.by && <small style={{ display: "block", color: "var(--mute)", marginTop: 4 }}>{it.by}{it.at ? ` · ${time(it.at)}` : ""}{it.note && run.completedAt ? ` · ${it.note}` : ""}</small>}
            </div>
            {!run.completedAt && (
              <div className="o-choice">
                <button type="button" aria-pressed={it.ok === true} onClick={() => answer(it, true)}>Yes</button>
                <button type="button" aria-pressed={it.ok === false} onClick={() => answer(it, false)}>No</button>
              </div>
            )}
          </div>
        ))}
      </div>
      {!run.completedAt && <button type="button" className="o-btn primary big" disabled={left > 0} onClick={finish}>{left > 0 ? `${left} checks to go` : "Finish checklist"}</button>}
      {run.items.some(i => i.photo) && <p className="sub" style={{ fontSize: 12.5 }}>Photo checks are taken on the staff app.</p>}
    </Sheet>
  );
}

function DayClose({ outletId, checklistsLeft }: { outletId: number; checklistsLeft: number }) {
  const { has } = useOutletScope();
  const day = useLoad<Day>(`/api/outlets/${outletId}/pos/day`, 60_000);
  const till = useLoad<Till>(`/api/outlets/${outletId}/till`, 60_000);
  const dash = useLoad<Live>(`/api/outlets/${outletId}/dashboard?period=Week`, 60_000);
  const [report, setReport] = useState(false);
  const d = day.data, t = till.data, live = dash.data?.live;
  if (!d || !t) return <section className="o-card"><Loading /></section>;
  const cur = d.currency;
  const openOrders = live ? live.waiting + live.preparing + live.ready : 0;
  const checks = [
    { ok: openOrders === 0, text: openOrders ? `${openOrders} orders still in the kitchen` : "Kitchen has no open orders", href: "/outlet/kitchen" },
    { ok: !live?.openTables, text: live?.openTables ? `${live.openTables} tables still open` : "Every table is closed", href: "/outlet/tables" },
    ...(has("Online") ? [{ ok: !live?.deliveriesOut, text: live?.deliveriesOut ? `${live.deliveriesOut} deliveries still out` : "No deliveries out", href: "/outlet/deliveries" }] : []),
    { ok: !t.open, text: t.open ? "Cash drawer still open: count and close it" : "Cash drawer counted and closed", href: "/outlet/pos" },
    { ok: checklistsLeft === 0, text: checklistsLeft ? `${checklistsLeft} checklists still to do` : "All checklists done", href: "/outlet/daily" },
  ];
  const lastCount = t.recent[0];

  return (
    <section className="o-card" style={{ alignSelf: "start" }}>
      <div className="o-card-head"><div><h2>Close the day</h2><p>Everything green means you can lock up.</p></div><Icon name="Moon" /></div>
      <div className="o-list">
        {checks.map(c => (
          <NextLink key={c.text} href={c.href} className="o-item" style={{ textDecoration: "none", color: "inherit" }}>
            <span className="o-avatar" style={{ background: c.ok ? "var(--p-mint)" : "var(--tint)", color: c.ok ? "var(--ok)" : "var(--red)" }}><Icon name={c.ok ? "Check" : "TriangleAlert"} size={18} /></span>
            <div><b style={{ fontWeight: 500 }}>{c.text}</b></div>
          </NextLink>
        ))}
      </div>
      <div className="o-sums" style={{ padding: "14px 0 0" }}>
        <div><span>Sales today</span><b>{money(d.sales, cur)}</b></div>
        <div><span>Bills</span><span>{d.bills}</span></div>
        <div><span>Refunds · voids</span><span>{money(d.refunds, cur)} · {d.voids}</span></div>
        {lastCount && <div><span>Last drawer count</span><span>{lastCount.difference === 0 ? "matched" : `${lastCount.difference > 0 ? "over" : "short"} ${money(Math.abs(lastCount.difference), cur)}`}</span></div>}
      </div>
      <button type="button" className="o-btn primary big" style={{ marginTop: 14 }} onClick={() => setReport(true)}><Icon name="Printer" size={18} />Day report</button>
      {report && (
        <Sheet title="Day report" onClose={() => setReport(false)}>
          <div className="o-sums" style={{ padding: 0 }}>
            <div><span>Date</span><span>{new Date().toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long", year: "numeric" })}</span></div>
            <div><span>Bills</span><span>{d.bills}</span></div>
            <div><span>Sales (incl. tax)</span><b>{money(d.sales, cur)}</b></div>
            <div><span>Offers given</span><span>{money(d.discounts, cur)}</span></div>
            <div><span>Refunds</span><span>{money(d.refunds, cur)}</span></div>
            <div><span>Voided bills</span><span>{d.voids} ({money(d.voidAmount, cur)})</span></div>
            {d.methods.map(m => <div key={m.method}><span>{m.method === "Tab" ? "Table bills" : m.method} ({m.count})</span><span>{money(m.amount, cur)}</span></div>)}
            {lastCount && <div className="total"><span>Cash counted</span><span>{money(lastCount.countedCash, cur)}{lastCount.difference ? ` (${lastCount.difference > 0 ? "+" : ""}${Math.round(lastCount.difference)})` : ""}</span></div>}
          </div>
          <button type="button" className="o-btn primary big" onClick={() => window.print()}><Icon name="Printer" size={18} />Print</button>
        </Sheet>
      )}
    </section>
  );
}
