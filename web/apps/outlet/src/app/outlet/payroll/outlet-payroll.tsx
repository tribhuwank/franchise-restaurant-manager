"use client";
import { useCallback, useEffect, useState } from "react";
import { call, download, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";

type Contribution = { name: string; employee: number; employer: number };
type Line = { id: number; staffId: number; name: string; role: string; hourlyRate: number; monthlySalary: number | null; daysWorked: number;
  regularHours: number; overtimeHours: number; regularPay: number; overtimePay: number; bonus: number; advance: number; note: string | null; gross: number;
  contributions: Contribution[]; employeeContributions: number; employerContributions: number; net: number; openClocks: number; paidAt: string | null; paidMethod: string | null };
type Terms = { dayHours: number; weekHours: number; overtimeRate: number; salaryHours: number; contributions: { name: string; employeePct: number; employerPct: number }[] };
type Run = { id: number; outlet: string; month: string; status: "Draft" | "Final"; currency: string; terms: Terms; finalizedAt: string | null; lines: Line[];
  gross: number; net: number; employerContributions: number; employerCost: number; unpaid: number; warnings: string[] };
type Summary = { id: number; month: string; status: string; currency: string; people: number; net: number; employerCost: number; unpaid: number };

const METHODS = ["Cash", "Bank", "eSewa", "Khalti", "UPI", "Cheque"];
const amount = (n: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(n).toLocaleString("en-IN")}`;
const monthName = (iso: string) => new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { month: "long", year: "numeric" });
const thisMonth = () => new Date().toISOString().slice(0, 7);
const lastMonth = () => { const d = new Date(); d.setDate(1); d.setMonth(d.getMonth() - 1); return d.toISOString().slice(0, 7); };

/**
 * One outlet's monthly payroll, the same steps as the phone app: work the month out from clock-ins, add bonuses and advances,
 * make it final once the month has ended, then mark each person paid. Final months post to the outlet's books.
 */
export function OutletPayroll({ outletId }: { outletId: number }) {
  const [runs, setRuns] = useState<Summary[] | null>(null);
  const [run, setRun] = useState<Run | null>(null);
  const [month, setMonth] = useState(lastMonth);
  const [method, setMethod] = useState("Bank");
  const [msg, setMsg] = useState<string | null>(null);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);
  const base = `/api/outlets/${outletId}/payroll`;

  const loadRuns = useCallback(() => { call<Summary[]>(`${base}/runs`).then(setRuns).catch(fail); }, [base, fail]);
  useEffect(loadRuns, [loadRuns]);

  const open = (id: number) => call<Run>(`${base}/runs/${id}`).then(r => { setRun(r); setMsg(null); }).catch(fail);
  const workOut = () => call<Run>(`${base}/runs`, { method: "POST", body: JSON.stringify({ month: `${month}-01` }) })
    .then(r => { setRun(r); setMsg(null); loadRuns(); }).catch(fail);
  const finalize = () => run && call<Run>(`${base}/runs/${run.id}/finalize`, { method: "POST" }).then(r => { setRun(r); setMsg(null); loadRuns(); }).catch(fail);
  const paid = (l: Line) => run && call<Run>(`${base}/runs/${run.id}/lines/${l.id}/paid`, { method: "POST", body: JSON.stringify({ method }) })
    .then(r => { setRun(r); loadRuns(); }).catch(fail);
  const edit = (l: Line, change: Partial<Pick<Line, "bonus" | "advance" | "note">>) => run &&
    call<Run>(`${base}/runs/${run.id}/lines/${l.id}`, { method: "PUT", body: JSON.stringify({ bonus: l.bonus, advance: l.advance, note: l.note, ...change }) })
      .then(setRun).catch(fail);

  return (
    <>
      {msg && <p className="err" role="alert">{msg}</p>}
      <div className="op-bar">
        <label>Month <input type="month" value={month} max={thisMonth()} onChange={e => setMonth(e.target.value)} /></label>
        <button type="button" className="pri small" onClick={workOut}><Icon name="Calculator" size={16} />Work out pay</button>
        <span className="fo-note">Uses everyone&apos;s clock records. A draft can be worked out again any time.</span>
      </div>

      {run && (
        <>
          <div className="fo-kpis">
            <section className="fo-kpi"><h2>{monthName(run.month)}</h2><b>{run.status === "Final" ? "Final" : "Draft"}</b><span className="fo-delta">{run.lines.length} people</span></section>
            <section className="fo-kpi"><h2>Gross pay</h2><b>{amount(run.gross, run.currency)}</b><span className="fo-delta">before deductions</span></section>
            <section className="fo-kpi"><h2>Take-home</h2><b>{amount(run.net, run.currency)}</b><span className="fo-delta">{run.status === "Final" ? `${run.unpaid} not paid yet` : "to pay out"}</span></section>
            <section className="fo-kpi"><h2>Total cost</h2><b>{amount(run.employerCost, run.currency)}</b><span className="fo-delta">with {amount(run.employerContributions, run.currency)} employer fund</span></section>
          </div>
          {run.warnings.length > 0 && <ul className="fo-work">{run.warnings.map((w, i) => <li key={i} className="warn"><Icon name="TriangleAlert" size={16} /><span>{w}</span></li>)}</ul>}
          <section className="panel">
            <div className="panel-head">
              <h2 className="fo-cap">Pay for {monthName(run.month)}</h2>
              <div className="op-actions">
                {run.status === "Final" && <label className="fo-note">Paid by <select value={method} onChange={e => setMethod(e.target.value)}>{METHODS.map(m => <option key={m}>{m}</option>)}</select></label>}
                <button type="button" className="small" onClick={() => download(`${base}/runs/${run.id}/csv`, `payroll-${run.outlet}-${run.month.slice(0, 7)}.csv`).catch(fail)}>CSV</button>
                {run.status === "Draft" && <button type="button" className="pri small" onClick={finalize}>Make final</button>}
              </div>
            </div>
            {run.lines.length === 0 ? <p className="empty">Nobody clocked in this month.</p> : (
              <div className="table-wrap"><table className="plain fo-table op-pay">
                <thead><tr><th>Person</th><th className="num">Days</th><th className="num">Hours</th><th className="num">Overtime</th><th className="num">Bonus</th>
                  <th className="num">Advance</th><th className="num">Gross</th><th className="num">Fund</th><th className="num">Take-home</th><th /></tr></thead>
                <tbody>{run.lines.map(l => (
                  <tr key={l.id}>
                    <td><b>{l.name}</b><small>{l.monthlySalary ? `${amount(l.monthlySalary, run.currency)}/month` : `${amount(l.hourlyRate, run.currency)}/hour`}{l.openClocks ? ` · ${l.openClocks} open clock-in` : ""}</small></td>
                    <td className="num">{l.daysWorked}</td>
                    <td className="num">{l.regularHours}</td>
                    <td className="num">{l.overtimeHours ? <>{l.overtimeHours}<small>{amount(l.overtimePay, run.currency)}</small></> : "—"}</td>
                    <td className="num">{run.status === "Draft"
                      ? <input className="op-num" type="number" min={0} defaultValue={l.bonus || ""} aria-label={`Bonus for ${l.name}`} onBlur={e => +e.target.value !== l.bonus && edit(l, { bonus: +e.target.value || 0 })} />
                      : l.bonus ? amount(l.bonus, run.currency) : "—"}</td>
                    <td className="num">{run.status === "Draft"
                      ? <input className="op-num" type="number" min={0} defaultValue={l.advance || ""} aria-label={`Advance for ${l.name}`} onBlur={e => +e.target.value !== l.advance && edit(l, { advance: +e.target.value || 0 })} />
                      : l.advance ? amount(l.advance, run.currency) : "—"}</td>
                    <td className="num">{amount(l.gross, run.currency)}</td>
                    <td className="num muted" title={l.contributions.map(c => `${c.name}: ${amount(c.employee, run.currency)} from pay, ${amount(c.employer, run.currency)} from you`).join("\n")}>{amount(l.employeeContributions, run.currency)}</td>
                    <td className="num"><b>{amount(l.net, run.currency)}</b></td>
                    <td className="num nowrap">{run.status !== "Final" ? null : l.paidAt
                      ? <span className="badge ok">Paid, {l.paidMethod}</span>
                      : <button type="button" className="small" onClick={() => paid(l)}>Mark paid</button>}</td>
                  </tr>
                ))}</tbody>
              </table></div>
            )}
            <p className="fo-foot">
              Overtime after {run.terms.dayHours} hours a day or {run.terms.weekHours} a week, at {run.terms.overtimeRate}× pay.
              {run.terms.contributions.map(c => ` ${c.name}: ${c.employeePct * 100}% from pay, ${c.employerPct * 100}% from the outlet.`).join("")}
              {" "}These follow the usual national rules; check them with your accountant. The fund and overtime rules can be changed in the phone app.
            </p>
          </section>
        </>
      )}

      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Past months</h2></div>
        {!runs ? <p className="sub">Loading…</p> : runs.length === 0 ? <p className="empty">No payroll yet. Pick a month and work out pay.</p> : (
          <div className="table-wrap"><table className="plain fo-table">
            <thead><tr><th>Month</th><th>Status</th><th className="num">People</th><th className="num">Take-home</th><th className="num">Total cost</th><th /></tr></thead>
            <tbody>{runs.map(r => (
              <tr key={r.id} className={`pick${run?.id === r.id ? " on" : ""}`} onClick={() => open(r.id)}>
                <td><b>{monthName(r.month)}</b></td>
                <td>{r.status === "Final" ? (r.unpaid ? <span className="badge warn">Final, {r.unpaid} unpaid</span> : <span className="badge ok">Paid</span>) : <span className="badge">Draft</span>}</td>
                <td className="num">{r.people}</td><td className="num">{amount(r.net, r.currency)}</td><td className="num">{amount(r.employerCost, r.currency)}</td>
                <td className="num"><button type="button" className="small">Open</button></td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
      </section>
    </>
  );
}
