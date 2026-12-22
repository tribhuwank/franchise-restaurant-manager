"use client";
import { useCallback, useEffect, useState } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Statement = {
  id: number; outletId: number; outlet: string; franchiseeName: string | null; month: string; currency: string; orders: number; netSales: number;
  royaltyRate: number; royalty: number; marketingRate: number; marketing: number; fee: number; feeTaxRate: number; tax: number; total: number;
  totalInr: number; status: "Draft" | "Issued" | "Paid"; paidAt: string | null; paymentReference: string | null; text: string;
};
type Agreement = { outletId: number; outlet: string; currency: string; franchiseeName: string; royaltyRate: number; marketingRate: number;
  monthlyFee: number; feeTaxRate: number; feeTaxName: string; startDate: string; endDate: string | null };
type Generated = { made: number; updated: number; skipped: string[]; statements: Statement[] };

const lastMonth = () => { const d = new Date(); d.setDate(1); d.setMonth(d.getMonth() - 1); return d.toISOString().slice(0, 7); };
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(v).toLocaleString("en-IN")}`;
const pc = (r: number) => `${+(r * 100).toFixed(2)}%`;

/** Monthly royalty, marketing fund and fees each franchised outlet owes head office. */
export default function RoyaltiesPage() {
  const [month, setMonth] = useState(lastMonth);
  const [rows, setRows] = useState<Statement[]>([]);
  const [terms, setTerms] = useState<Agreement[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const [open, setOpen] = useState<Statement | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => {
    call<Statement[]>(`/api/royalties?month=${month}-01`).then(setRows).catch(fail);
    call<Agreement[]>("/api/agreements").then(setTerms).catch(fail);
  }, [month]);
  useEffect(load, [load]);

  async function generate() {
    setMsg(null);
    try {
      const r = await call<Generated>("/api/royalties/generate", { method: "POST", body: JSON.stringify({ month: `${month}-01` }) });
      setRows(r.statements);
      setMsg(`${r.made} new and ${r.updated} refreshed.${r.skipped.length ? ` Skipped: ${r.skipped.join("; ")}.` : ""}`);
    } catch (e) { fail(e); }
  }
  async function act(s: Statement, path: "issue" | "paid") {
    setMsg(null);
    try {
      const body = path === "paid" ? JSON.stringify({ reference: window.prompt(`Payment reference for ${s.outlet} (optional)`) ?? "" }) : undefined;
      await call(`/api/royalties/${s.id}/${path}`, { method: "POST", body });
      load();
    } catch (e) { fail(e); }
  }

  const due = rows.reduce((a, s) => a + s.totalInr, 0);
  const unpaid = rows.filter(s => s.status !== "Paid").reduce((a, s) => a + s.totalInr, 0);
  return (
    <>
      <PageHead title="Royalties" sub="What each outlet owes head office each month."
        help={<>Each outlet pays a share of its net sales before tax (after refunds), a marketing fund share and a fixed monthly fee, plus GST or VAT on those. Each outlet&apos;s month follows its local time. Drafts are worked out again each time; issued statements don&apos;t change.</>} />
      <div className="filters">
        <label>Month<input type="month" value={month} onChange={e => setMonth(e.target.value)} style={{ width: 170 }} /></label>
        <button className="pri" onClick={generate}>Work out statements</button>
      </div>
      {msg && <p>{msg}</p>}
      {rows.length > 0 && (
        <div className="kpis">
          <div><b>{money(due)}</b><span>Due for the month</span></div>
          <div><b>{money(unpaid)}</b><span>Not paid yet</span></div>
          <div><b>{rows.filter(s => s.status === "Draft").length}</b><span>Drafts to issue</span></div>
        </div>
      )}
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th className="num">Net sales</th><th className="num">Royalty</th><th className="num">Marketing</th><th className="num">Fee</th><th className="num">Tax</th><th className="num">Total</th><th>Status</th><th></th></tr></thead>
          <tbody>
            {rows.length === 0 && <tr><td colSpan={9} className="sub">No statements for this month yet. Pick a finished month and work them out.</td></tr>}
            {rows.map(s => (
              <tr key={s.id}>
                <td><button className="linkish" onClick={() => setOpen(open?.id === s.id ? null : s)}>{s.outlet}</button></td>
                <td className="num">{amt(s.netSales, s.currency)}</td>
                <td className="num">{amt(s.royalty, s.currency)}</td>
                <td className="num">{amt(s.marketing, s.currency)}</td>
                <td className="num">{amt(s.fee, s.currency)}</td>
                <td className="num">{amt(s.tax, s.currency)}</td>
                <td className="num"><b>{amt(s.total, s.currency)}</b></td>
                <td><span className="pill">{s.status}</span>{s.paymentReference ? ` ${s.paymentReference}` : ""}</td>
                <td>{s.status === "Draft" ? <button onClick={() => act(s, "issue")}>Issue</button> : s.status === "Issued" ? <button onClick={() => act(s, "paid")}>Mark paid</button> : null}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {open && <pre style={{ background: "var(--soft)", padding: 16, borderRadius: 8, overflowX: "auto" }}>{open.text}</pre>}

      <h2>Terms</h2>
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th>Franchisee</th><th className="num">Royalty</th><th className="num">Marketing</th><th className="num">Monthly fee</th><th className="num">Tax on fees</th><th>From</th></tr></thead>
          <tbody>
            {terms.map(a => (
              <tr key={a.outletId}>
                <td>{a.outlet}</td><td>{a.franchiseeName}</td><td className="num">{pc(a.royaltyRate)}</td><td className="num">{pc(a.marketingRate)}</td>
                <td className="num">{amt(a.monthlyFee, a.currency)}</td><td className="num">{a.feeTaxName} {pc(a.feeTaxRate)}</td><td>{a.startDate}{a.endDate ? ` to ${a.endDate}` : ""}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="sub">Tax on fees is a setting per outlet (18% GST in India, 13% VAT in Nepal to start). Check the rates, and any tax to withhold on payments across the border, with your accountant.</p>
    </>
  );
}
