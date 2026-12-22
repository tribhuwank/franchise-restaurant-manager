"use client";
import { useCallback, useEffect, useState } from "react";
import { call, download, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Row = { outletId: number; outlet: string; runId: number | null; currency: string; status: string; people: number; gross: number;
  net: number; employerCost: number; employerCostInr: number; unpaid: number };

const lastMonth = () => { const d = new Date(); d.setDate(1); d.setMonth(d.getMonth() - 1); return d.toISOString().slice(0, 7); };
const money = (v: number, cur: string) => new Intl.NumberFormat("en-IN", { style: "currency", currency: cur, maximumFractionDigits: 0 }).format(v);

/** Every outlet's monthly payroll: what managers worked out from clock-ins, whether it is final, and who is still unpaid. */
export default function PayrollPage() {
  const [month, setMonth] = useState(lastMonth());
  const [rows, setRows] = useState<Row[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => {
    call<{ month: string; rows: Row[] }>(`/api/reports/payroll?month=${month}-01`)
      .then(x => { setRows(x.rows); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [month]);
  useEffect(load, [load]);
  const totalInr = rows?.reduce((a, r) => a + r.employerCostInr, 0) ?? 0;

  return (
    <>
      <PageHead title="Payroll" sub="What each outlet pays its staff this month."
        help={<>Outlet managers work out each month on the phone (Staff tab, Payroll) from staff clock-ins, add bonuses and advances, make it final and mark each person paid.
        Overtime and fund rates (Nepal SSF, India PF and ESI) start from national rules; check them with your accountant.</>} />
      <div className="filters">
        <label>Month <input type="month" value={month} onChange={e => setMonth(e.target.value)} /></label>
      </div>
      {error && <p className="err">{error}</p>}
      {rows && (
        <table>
          <thead><tr><th>Outlet</th><th>Status</th><th className="num">People</th><th className="num">Gross pay</th><th className="num">Take-home</th>
            <th className="num">Total cost</th><th className="num">Total cost (INR)</th><th className="num">Not paid</th><th /></tr></thead>
          <tbody>
            {rows.map(r => (
              <tr key={r.outletId}>
                <td>{r.outlet}</td><td>{r.status}</td><td className="num">{r.people}</td>
                <td className="num">{money(r.gross, r.currency)}</td><td className="num">{money(r.net, r.currency)}</td>
                <td className="num">{money(r.employerCost, r.currency)}</td><td className="num">{money(r.employerCostInr, "INR")}</td>
                <td className="num">{r.status === "Final" ? r.unpaid : "—"}</td>
                <td>{r.runId && <button onClick={() => download(`/api/outlets/${r.outletId}/payroll/runs/${r.runId}/csv`, `payroll-${r.outlet}-${month}.csv`)}>CSV</button>}</td>
              </tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={6}>All outlets (NPR at 1.6 to the rupee)</td><td className="num">{money(totalInr, "INR")}</td><td colSpan={2} /></tr></tfoot>
        </table>
      )}
    </>
  );
}
