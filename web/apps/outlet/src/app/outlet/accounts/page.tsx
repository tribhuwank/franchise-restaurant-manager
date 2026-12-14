"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, download, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Book = { book: string; name: string; currency: string; fiscalYearStart: string; today: string; taxName: string };
type Line = { code: string; name: string; amount: number };
type Pnl = { currency: string; income: Line[]; totalIncome: number; expenses: Line[]; totalExpenses: number; profit: number; foodCostShare: number | null; labourShare: number | null };
type Sheet = { currency: string; assets: Line[]; totalAssets: number; liabilities: Line[]; totalLiabilities: number; equity: Line[]; totalEquity: number; balanced: boolean };
type Ledger = { currency: string; code: string; account: string; opening: number; closing: number;
  rows: { journalId: number; date: string; source: string; memo: string; debit: number; credit: number; balance: number }[] };
type Tax = { currency: string; taxName: string; months: { month: string; taxableSales: number; outputTax: number; inputTax: number; net: number }[]; outputTax: number; inputTax: number; net: number };
type Journal = { id: number; date: string; source: string; memo: string; reversed: boolean; lines: { accountCode: string; account: string; debit: number; credit: number; note: string | null }[] };
type Account = { code: string; name: string; type: string; active: boolean };

const VIEWS = ["Profit and loss", "Cash and bank", "Balance sheet", "Tax", "Journals"] as const;
type View = (typeof VIEWS)[number];
const SOURCES: Record<string, string> = { sale: "Sale", void: "Cancelled", refund: "Refund", purchase: "Purchase", payroll: "Payroll", "salary-paid": "Salary paid",
  royalty: "Royalty", "royalty-paid": "Royalty paid", "rider-pay": "Rider pay", "gift-card": "Gift card sold", "gift-card-void": "Gift card cancelled", kitchen: "Central kitchen", manual: "Entered here" };
const KINDS = [
  { key: "expense", label: "An expense (rent, bills, repairs…)" },
  { key: "supplier", label: "Paying a supplier we owe" },
  { key: "deposit", label: "Cash from the till to the bank" },
] as const;
type Kind = (typeof KINDS)[number]["key"];
const FROM = [{ code: "1000", label: "Cash in till" }, { code: "1010", label: "Bank" }, { code: "2000", label: "Not paid yet (owe the supplier)" }];
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { minimumFractionDigits: 0, maximumFractionDigits: 2 })}`;
const day = (iso: string) => new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric" });

/**
 * The outlet's own books, posted automatically from sales, refunds, received stock, payroll and royalties.
 * The manager adds what the app can't see: rent, bills, paying suppliers and cash taken to the bank.
 */
export default function OutletAccounts() {
  const scope = useOutletScope();
  const book = scope.outletId ? String(scope.outletId) : null;
  const [info, setInfo] = useState<Book | null>(null);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [view, setView] = useState<View>("Profit and loss");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [cashCode, setCashCode] = useState("1000");
  const [loaded, setLoaded] = useState<{ view: View; d: unknown } | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const [entry, setEntry] = useState({ kind: "expense" as Kind, date: "", memo: "", account: "6200", amount: "", from: "1000" });
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);

  useEffect(() => {
    if (!book) return;
    call<Book[]>("/api/accounting/books").then(b => {
      const mine = b.find(x => x.book === book);
      if (!mine) return;
      setInfo(mine);
      // Open on this month so far; the financial year is a click away.
      setFrom(mine.today.slice(0, 8) + "01"); setTo(mine.today); setEntry(e => ({ ...e, date: mine.today }));
    }).catch(fail);
    call<Account[]>("/api/accounting/accounts").then(a => setAccounts(a.filter(x => x.active))).catch(fail);
  }, [book, fail]);

  const load = useCallback(() => {
    if (!book || !from || !to) return;
    const range = `from=${from}&to=${to}`;
    const path: Record<View, string> = {
      "Profit and loss": `/api/accounting/${book}/pnl?${range}`,
      "Cash and bank": `/api/accounting/${book}/ledger?account=${cashCode}&${range}`,
      "Balance sheet": `/api/accounting/${book}/balance-sheet?at=${to}`,
      Tax: `/api/accounting/${book}/tax?${range}`,
      Journals: `/api/accounting/${book}/journals?${range}`,
    };
    call<unknown>(path[view]).then(d => { setLoaded({ view, d }); setMsg(null); }).catch(fail);
  }, [book, from, to, view, cashCode, fail]);
  useEffect(load, [load]);

  async function record(e: FormEvent) {
    e.preventDefault();
    const n = Math.round((+entry.amount || 0) * 100) / 100;
    if (n <= 0) { setMsg("Enter an amount."); return; }
    const lines = entry.kind === "expense" ? [{ accountCode: entry.account, debit: n, credit: 0 }, { accountCode: entry.from, debit: 0, credit: n }]
      : entry.kind === "supplier" ? [{ accountCode: "2000", debit: n, credit: 0 }, { accountCode: entry.from === "2000" ? "1010" : entry.from, debit: 0, credit: n }]
      : [{ accountCode: "1010", debit: n, credit: 0 }, { accountCode: "1000", debit: 0, credit: n }];
    const memo = entry.memo.trim() || (entry.kind === "deposit" ? "Cash taken to the bank" : "");
    try {
      await call(`/api/accounting/${book}/journals`, { method: "POST", body: JSON.stringify({ date: entry.date, memo, lines }) });
      setDone(`Recorded: ${memo}, ${amt(n, info?.currency ?? "INR")}.`); setMsg(null);
      setEntry(x => ({ ...x, memo: "", amount: "" })); load();
    } catch (err) { fail(err); setDone(null); }
  }
  const reverse = (id: number) => call(`/api/accounting/${book}/journals/${id}/reverse`, { method: "POST" }).then(load).catch(fail);

  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (!info) return msg ? <p className="err">{msg}</p> : <p className="sub">Loading…</p>;
  const data = loaded?.view === view ? loaded.d : null;
  const cur = info.currency;
  const expenseAccounts = accounts.filter(a => a.type === "Expense" && !["6000", "6010", "6020", "6100", "6110", "6120", "6130", "5100"].includes(a.code));
  const Rows = ({ list }: { list: Line[] }) => <>{list.map(l => <tr key={l.code}><td><b>{l.name}</b><small>{l.code}</small></td><td className="num">{amt(l.amount, cur)}</td></tr>)}</>;

  return (
    <div className="dash fo op">
      <div className="dash-head">
        <div>
          <h1>Accounts</h1>
          <p className="sub">{info.name}&apos;s own books in {cur}. Sales, refunds, stock received, payroll and royalties post by themselves. Add rent, bills and supplier payments below.</p>
        </div>
        <div className="op-actions">
          <button type="button" className="small" onClick={() => download(`/api/accounting/${book}/export.csv?from=${from}&to=${to}`, `accounts-${info.name}.csv`).catch(fail)}>CSV for accountant</button>
          <button type="button" className="small" onClick={() => download(`/api/accounting/${book}/export-tally.xml?from=${from}&to=${to}`, `tally-${info.name}.xml`).catch(fail)}>Tally</button>
        </div>
      </div>

      <div className="op-bar">
        <label>From <input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{view === "Balance sheet" ? "As at" : "To"} <input type="date" value={to} onChange={e => setTo(e.target.value)} /></label>
        <button type="button" className="small" onClick={() => { setFrom(info.today.slice(0, 8) + "01"); setTo(info.today); }}>This month</button>
        <button type="button" className="small" onClick={() => { setFrom(info.fiscalYearStart); setTo(info.today); }}>This financial year</button>
      </div>
      <div className="seg compact" role="tablist" aria-label="Reports">
        {VIEWS.map(v => <button key={v} type="button" role="tab" aria-selected={view === v} onClick={() => setView(v)}>{v}</button>)}
      </div>
      {msg && <p className="err" role="alert">{msg}</p>}

      <div className="fo-grid">
        <div className="fo-main">
          {view === "Profit and loss" && !!data && (() => {
            const p = data as Pnl;
            return (
              <>
                <div className="fo-kpis">
                  <section className="fo-kpi"><h2>Income</h2><b>{amt(Math.round(p.totalIncome), cur)}</b></section>
                  <section className="fo-kpi"><h2>Costs</h2><b>{amt(Math.round(p.totalExpenses), cur)}</b></section>
                  <section className="fo-kpi"><h2>{p.profit >= 0 ? "Profit" : "Loss"}</h2><b className={p.profit >= 0 ? "up" : "down"}>{amt(Math.round(p.profit), cur)}</b></section>
                  <section className="fo-kpi"><h2>Food · staff cost</h2><b>{p.foodCostShare === null ? "—" : `${Math.round(p.foodCostShare * 100)}%`} · {p.labourShare === null ? "—" : `${Math.round(p.labourShare * 100)}%`}</b><span className="fo-delta">of food sales</span></section>
                </div>
                <section className="panel">
                  <table className="plain fo-table"><tbody>
                    <tr><th colSpan={2}>Income</th></tr><Rows list={p.income} /><tr><td><b>Total income</b></td><td className="num"><b>{amt(p.totalIncome, cur)}</b></td></tr>
                    <tr><th colSpan={2}>Costs</th></tr><Rows list={p.expenses} /><tr><td><b>Total costs</b></td><td className="num"><b>{amt(p.totalExpenses, cur)}</b></td></tr>
                    <tr><td><b>{p.profit >= 0 ? "Profit" : "Loss"}</b></td><td className={`num ${p.profit >= 0 ? "up" : "down"}`}><b>{amt(p.profit, cur)}</b></td></tr>
                  </tbody></table>
                </section>
              </>
            );
          })()}

          {view === "Cash and bank" && (
            <section className="panel">
              <div className="panel-head">
                <div className="seg compact" role="group" aria-label="Account">
                  {[["1000", "Cash in till"], ["1010", "Bank"], ["1020", "Card to settle"], ["1030", "Wallet / UPI to settle"]].map(([c, l]) =>
                    <button key={c} type="button" aria-pressed={cashCode === c} onClick={() => setCashCode(c)}>{l}</button>)}
                </div>
                {!!data && <span className="fo-note">Opening {amt((data as Ledger).opening, cur)} · closing <b>{amt((data as Ledger).closing, cur)}</b></span>}
              </div>
              {!!data && ((data as Ledger).rows.length === 0 ? <p className="empty">Nothing in or out in these dates.</p> : (
                <div className="table-wrap"><table className="plain fo-table">
                  <thead><tr><th>Date</th><th>What</th><th className="num">In</th><th className="num">Out</th><th className="num">Balance</th></tr></thead>
                  <tbody>{(data as Ledger).rows.slice().reverse().slice(0, 300).map((r, i) => (
                    <tr key={i}><td className="nowrap">{day(r.date)}</td><td>{r.memo}<small>{SOURCES[r.source] ?? r.source}</small></td>
                      <td className="num up">{r.debit ? amt(r.debit, cur) : ""}</td><td className="num down">{r.credit ? amt(r.credit, cur) : ""}</td><td className="num">{amt(r.balance, cur)}</td></tr>
                  ))}</tbody>
                </table></div>
              ))}
            </section>
          )}

          {view === "Balance sheet" && !!data && (() => {
            const s = data as Sheet;
            return (
              <section className="panel">
                <table className="plain fo-table"><tbody>
                  <tr><th colSpan={2}>What the outlet has</th></tr><Rows list={s.assets} /><tr><td><b>Total</b></td><td className="num"><b>{amt(s.totalAssets, cur)}</b></td></tr>
                  <tr><th colSpan={2}>What it owes</th></tr><Rows list={s.liabilities} /><tr><td><b>Total</b></td><td className="num"><b>{amt(s.totalLiabilities, cur)}</b></td></tr>
                  <tr><th colSpan={2}>Owner&apos;s share</th></tr><Rows list={s.equity} /><tr><td><b>Total</b></td><td className="num"><b>{amt(s.totalEquity, cur)}</b></td></tr>
                </tbody></table>
                <p className="fo-foot">{s.balanced ? "The books balance." : "The books don't balance: tell head office."}</p>
              </section>
            );
          })()}

          {view === "Tax" && !!data && (() => {
            const t = data as Tax;
            return (
              <section className="panel">
                <div className="panel-head"><h2 className="fo-cap">{t.taxName} by month</h2><span className="fo-note">To pay: <b>{amt(t.net, cur)}</b></span></div>
                {t.months.length === 0 ? <p className="empty">No tax in these dates.</p> : (
                  <div className="table-wrap"><table className="plain fo-table">
                    <thead><tr><th>Month</th><th className="num">Taxable sales</th><th className="num">{t.taxName} collected</th><th className="num">{t.taxName} paid</th><th className="num">To pay</th></tr></thead>
                    <tbody>{t.months.map(m => <tr key={m.month}><td><b>{m.month}</b></td><td className="num">{amt(m.taxableSales, cur)}</td><td className="num">{amt(m.outputTax, cur)}</td><td className="num">{amt(m.inputTax, cur)}</td><td className="num"><b>{amt(m.net, cur)}</b></td></tr>)}</tbody>
                  </table></div>
                )}
                <p className="fo-foot">Check the return with your accountant before filing.</p>
              </section>
            );
          })()}

          {view === "Journals" && !!data && (
            <section className="panel">
              {(data as Journal[]).length === 0 ? <p className="empty">No entries in these dates.</p> : (
                <div className="table-wrap"><table className="plain fo-table">
                  <thead><tr><th>Date</th><th>What</th><th>Accounts</th><th className="num">Amount</th><th /></tr></thead>
                  <tbody>{(data as Journal[]).slice(0, 200).map(j => (
                    <tr key={j.id}>
                      <td className="nowrap">{day(j.date)}</td>
                      <td>{j.memo}<small>{SOURCES[j.source] ?? j.source}{j.reversed ? " · reversed" : ""}</small></td>
                      <td>{j.lines.map((l, i) => <small key={i}>{l.debit ? "To" : "From"} {l.account}</small>)}</td>
                      <td className="num">{amt(j.lines.reduce((a, l) => a + l.debit, 0), cur)}</td>
                      <td className="num">{j.source === "manual" && !j.reversed && !j.memo.startsWith("Reverses:") && <button type="button" className="small" onClick={() => reverse(j.id)}>Undo</button>}</td>
                    </tr>
                  ))}</tbody>
                </table></div>
              )}
              <p className="fo-foot">Entries are never deleted. Undo adds an opposite entry dated today.</p>
            </section>
          )}
        </div>

        <aside className="fo-rail">
          <form className="panel op-form one" onSubmit={record}>
            <h2 className="fo-cap">Record money going out</h2>
            <label className="wide">What is it<select value={entry.kind} onChange={e => setEntry({ ...entry, kind: e.target.value as Kind })}>{KINDS.map(k => <option key={k.key} value={k.key}>{k.label}</option>)}</select></label>
            {entry.kind === "expense" && <label className="wide">Cost type<select value={entry.account} onChange={e => setEntry({ ...entry, account: e.target.value })}>{expenseAccounts.map(a => <option key={a.code} value={a.code}>{a.name}</option>)}</select></label>}
            {entry.kind !== "deposit" && <label className="wide">Paid from<select value={entry.from} onChange={e => setEntry({ ...entry, from: e.target.value })}>
              {FROM.filter(f => entry.kind === "expense" || f.code !== "2000").map(f => <option key={f.code} value={f.code}>{f.label}</option>)}
            </select></label>}
            <label className="wide">Note<input value={entry.memo} onChange={e => setEntry({ ...entry, memo: e.target.value })} placeholder={entry.kind === "deposit" ? "Cash taken to the bank" : "For example: December rent"} required={entry.kind !== "deposit"} maxLength={200} /></label>
            <label>Date<input type="date" value={entry.date} max={info.today} onChange={e => setEntry({ ...entry, date: e.target.value })} required /></label>
            <label>Amount ({cur === "NPR" ? "Rs" : "₹"})<input type="number" min={0} step="0.01" value={entry.amount} onChange={e => setEntry({ ...entry, amount: e.target.value })} required /></label>
            <div className="op-actions wide"><button type="submit" className="pri small"><Icon name="Receipt" size={16} />Record</button></div>
            {done && <p className="fo-foot up">{done}</p>}
          </form>
          <section className="panel">
            <h2 className="fo-cap">Good to know</h2>
            <p className="fo-foot">Financial year from {day(info.fiscalYearStart)}. Tax here is {info.taxName}. Salaries post when you make a month&apos;s payroll final; royalties post when head office issues the bill.</p>
          </section>
        </aside>
      </div>
    </div>
  );
}
