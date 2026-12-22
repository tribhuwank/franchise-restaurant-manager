"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useCallback, useEffect, useState } from "react";
import { call, download, money, pct, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Book = { book: string; name: string; currency: string; fiscalYearStart: string; today: string; taxName: string };
type Line = { code: string; name: string; amount: number };
type Pnl = { currency: string; from: string; to: string; income: Line[]; totalIncome: number; expenses: Line[]; totalExpenses: number; profit: number;
  foodCostShare: number | null; labourShare: number | null };
type Sheet = { currency: string; at: string; assets: Line[]; totalAssets: number; liabilities: Line[]; totalLiabilities: number; equity: Line[]; totalEquity: number; balanced: boolean };
type Trial = { currency: string; rows: { code: string; name: string; type: string; debit: number; credit: number }[]; debit: number; credit: number };
type Ledger = { currency: string; code: string; account: string; opening: number; closing: number;
  rows: { journalId: number; date: string; source: string; memo: string; debit: number; credit: number; balance: number }[] };
type Tax = { currency: string; taxName: string; months: { month: string; taxableSales: number; outputTax: number; inputTax: number; net: number }[];
  outputTax: number; inputTax: number; net: number };
type Journal = { id: number; date: string; source: string; sourceKey: string | null; memo: string; currency: string; reversed: boolean;
  lines: { accountCode: string; account: string; debit: number; credit: number; note: string | null }[] };
type Account = { id: number; code: string; name: string; type: string; system: boolean; active: boolean };
type Consolidated = { books: { book: string; name: string; currency: string; incomeInr: number; expensesInr: number; profitInr: number }[];
  incomeInr: number; expensesInr: number; profitInr: number; intercompanyInr: number };

const VIEWS = ["Profit and loss", "Balance sheet", "Trial balance", "Cash book", "Tax", "Journals", "Chart of accounts", "All books"] as const;
type View = (typeof VIEWS)[number];
const SOURCES: Record<string, string> = {
  sale: "Sale", void: "Cancelled", refund: "Refund", purchase: "Purchase", payroll: "Payroll", "salary-paid": "Salary paid",
  royalty: "Royalty", "royalty-paid": "Royalty paid", "rider-pay": "Rider pay", "gift-card": "Gift card sold", "gift-card-void": "Gift card cancelled", manual: "Manual",
};
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
const blank = () => [{ accountCode: "", debit: "", credit: "", note: "" }, { accountCode: "", debit: "", credit: "", note: "" }];

/** The franchise's own books: one per outlet in its currency and one for head office in rupees, posted automatically from the app. */
export default function AccountsPage() {
  const [books, setBooks] = useState<Book[]>([]);
  const [book, setBook] = useState("");
  const [view, setView] = useState<View>("Profit and loss");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [ledgerCode, setLedgerCode] = useState("1000");
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [loaded, setLoaded] = useState<{ view: View; d: unknown } | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [lines, setLines] = useState(blank);
  const [memo, setMemo] = useState("");
  const [jDate, setJDate] = useState("");
  const [newAcc, setNewAcc] = useState({ code: "", name: "", type: "Expense" });

  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const info = books.find(b => b.book === book);

  useEffect(() => {
    call<Book[]>("/api/accounting/books").then(b => {
      setBooks(b);
      if (b.length) { setBook(b[0].book); setFrom(b[0].fiscalYearStart); setTo(b[0].today); setJDate(b[0].today); }
    }).catch(fail);
    call<Account[]>("/api/accounting/accounts").then(setAccounts).catch(fail);
  }, []);

  const pickBook = (id: string) => {
    const b = books.find(x => x.book === id);
    setBook(id);
    if (b) { setFrom(b.fiscalYearStart); setTo(b.today); setJDate(b.today); }
  };

  const load = useCallback(() => {
    if (!book || !from || !to) return;
    const range = `from=${from}&to=${to}`;
    const path: Record<View, string> = {
      "Profit and loss": `/api/accounting/${book}/pnl?${range}`,
      "Balance sheet": `/api/accounting/${book}/balance-sheet?at=${to}`,
      "Trial balance": `/api/accounting/${book}/trial-balance?${range}`,
      "Cash book": `/api/accounting/${book}/ledger?account=${ledgerCode}&${range}`,
      Tax: `/api/accounting/${book}/tax?${range}`,
      Journals: `/api/accounting/${book}/journals?${range}`,
      "Chart of accounts": "/api/accounting/accounts",
      "All books": `/api/accounting/consolidated?${range}`,
    };
    call<unknown>(path[view]).then(d => { setLoaded({ view, d }); setMsg(null); if (view === "Chart of accounts") setAccounts(d as Account[]); }).catch(fail);
  }, [book, from, to, view, ledgerCode]);
  useEffect(load, [load]);

  // Only show what was loaded for the view on screen, so a report is never drawn with another report's data.
  const data = loaded?.view === view ? loaded.d : null;
  const cur = info?.currency ?? "INR";
  const debit = lines.reduce((a, l) => a + (+l.debit || 0), 0);
  const credit = lines.reduce((a, l) => a + (+l.credit || 0), 0);

  async function saveJournal() {
    try {
      await call(`/api/accounting/${book}/journals`, { method: "POST", body: JSON.stringify({
        date: jDate, memo, lines: lines.filter(l => l.accountCode).map(l => ({ accountCode: l.accountCode, debit: +l.debit || 0, credit: +l.credit || 0, note: l.note || null })),
      }) });
      setLines(blank()); setMemo(""); load();
    } catch (e) { fail(e); }
  }
  async function reverse(id: number) {
    try { await call(`/api/accounting/${book}/journals/${id}/reverse`, { method: "POST" }); load(); } catch (e) { fail(e); }
  }
  async function addAccount() {
    try {
      await call("/api/accounting/accounts", { method: "POST", body: JSON.stringify(newAcc) });
      setNewAcc({ code: "", name: "", type: "Expense" }); load();
    } catch (e) { fail(e); }
  }

  const Rows = ({ list, c }: { list: Line[]; c: string }) => <>{list.map(l => (
    <tr key={l.code}><td>{l.code}</td><td>{l.name}</td><td className="num">{amt(l.amount, c)}</td></tr>
  ))}</>;
  const Total = ({ label, v, c }: { label: string; v: number; c: string }) => (
    <tr><td /><td><b>{label}</b></td><td className="num"><b>{amt(v, c)}</b></td></tr>
  );

  return (
    <>
      <PageHead title="Accounts" sub="The franchise's books: profit, balances, tax and journals."
        help={<><BrandName />&apos; own double-entry books. Sales, refunds, received supplier orders, payroll, royalties and rider pay are posted automatically, once each.
        Rent, bills, paying suppliers and money reaching the bank go in as manual journals.</>} />
      <div className="filters">
        <label>Book
          <select value={book} onChange={e => pickBook(e.target.value)}>
            {books.map(b => <option key={b.book} value={b.book}>{b.name} ({b.currency})</option>)}
          </select>
        </label>
        <label>From<input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>{view === "Balance sheet" ? "As at" : "To"}<input type="date" value={to} onChange={e => setTo(e.target.value)} /></label>
        <button onClick={() => info && download(`/api/accounting/${book}/export.csv?from=${from}&to=${to}`, `journals-${info.name}.csv`).catch(fail)}>ERPNext CSV</button>
        <button onClick={() => info && download(`/api/accounting/${book}/export-tally.xml?from=${from}&to=${to}`, `tally-${info.name}.xml`).catch(fail)}>Tally XML</button>
      </div>
      {info && <p className="sub">Financial year from {info.fiscalYearStart}. Tax: {book === "hq" ? "GST" : info.taxName}.</p>}
      <div className="seg" role="group" aria-label="Report">
        {VIEWS.map(v => <button key={v} aria-pressed={view === v} onClick={() => setView(v)}>{v}</button>)}
      </div>
      {msg && <p className="err">{msg}</p>}

      {view === "Profit and loss" && !!data && (() => {
        const p = data as Pnl;
        return (
          <>
            <div className="kpis">
              <div><b>{money(p.totalIncome, p.currency)}</b><span>Income</span></div>
              <div><b>{money(p.totalExpenses, p.currency)}</b><span>Expenses</span></div>
              <div><b className={p.profit >= 0 ? "up" : "down"}>{money(p.profit, p.currency)}</b><span>{p.profit >= 0 ? "Profit" : "Loss"}</span></div>
              {p.foodCostShare !== null && <div><b>{pct(p.foodCostShare)}</b><span>Food purchases of sales</span></div>}
              {p.labourShare !== null && <div><b>{pct(p.labourShare)}</b><span>Staff and riders of sales</span></div>}
            </div>
            <div className="scroll"><table>
              <thead><tr><th>Code</th><th>Account</th><th className="num">Amount</th></tr></thead>
              <tbody>
                <tr><td colSpan={3}><b>Income</b></td></tr>
                <Rows list={p.income} c={p.currency} /><Total label="Total income" v={p.totalIncome} c={p.currency} />
                <tr><td colSpan={3}><b>Expenses</b></td></tr>
                <Rows list={p.expenses} c={p.currency} /><Total label="Total expenses" v={p.totalExpenses} c={p.currency} />
                <Total label={p.profit >= 0 ? "Net profit" : "Net loss"} v={p.profit} c={p.currency} />
              </tbody>
            </table></div>
          </>
        );
      })()}

      {view === "Balance sheet" && !!data && (() => {
        const s = data as Sheet;
        return (
          <>
            <p><span className="pill" style={{ background: s.balanced ? "var(--ok)" : "var(--bad)", color: "#fff" }}>{s.balanced ? "Balances" : "Does not balance"}</span> As at {s.at}</p>
            <div className="two">
              <section><h2>Assets</h2><table><tbody><Rows list={s.assets} c={s.currency} /><Total label="Total assets" v={s.totalAssets} c={s.currency} /></tbody></table></section>
              <section>
                <h2>Liabilities and equity</h2>
                <table><tbody>
                  <Rows list={s.liabilities} c={s.currency} /><Total label="Total liabilities" v={s.totalLiabilities} c={s.currency} />
                  <Rows list={s.equity} c={s.currency} /><Total label="Total equity" v={s.totalEquity} c={s.currency} />
                  <Total label="Liabilities and equity" v={s.totalLiabilities + s.totalEquity} c={s.currency} />
                </tbody></table>
              </section>
            </div>
          </>
        );
      })()}

      {view === "Trial balance" && !!data && (() => {
        const t = data as Trial;
        return (
          <div className="scroll"><table>
            <thead><tr><th>Code</th><th>Account</th><th>Type</th><th className="num">Debit</th><th className="num">Credit</th></tr></thead>
            <tbody>
              {t.rows.map(r => <tr key={r.code + r.name}><td>{r.code}</td><td>{r.name}</td><td>{r.type}</td>
                <td className="num">{r.debit ? amt(r.debit, t.currency) : ""}</td><td className="num">{r.credit ? amt(r.credit, t.currency) : ""}</td></tr>)}
              <tr><td /><td><b>Totals</b></td><td /><td className="num"><b>{amt(t.debit, t.currency)}</b></td><td className="num"><b>{amt(t.credit, t.currency)}</b></td></tr>
            </tbody>
          </table></div>
        );
      })()}

      {view === "Cash book" && (
        <>
          <div className="filters">
            <label>Account
              <select value={ledgerCode} onChange={e => setLedgerCode(e.target.value)}>
                {accounts.map(a => <option key={a.code} value={a.code}>{a.code} {a.name}</option>)}
              </select>
            </label>
          </div>
          {!!data && (() => {
            const l = data as Ledger;
            return (
              <div className="scroll"><table>
                <thead><tr><th>Date</th><th>Type</th><th>Details</th><th className="num">In (Dr)</th><th className="num">Out (Cr)</th><th className="num">Balance</th></tr></thead>
                <tbody>
                  <tr><td>{from}</td><td /><td><b>Opening balance</b></td><td /><td /><td className="num">{amt(l.opening, l.currency)}</td></tr>
                  {l.rows.map((r, i) => <tr key={`${r.journalId}-${i}`}><td>{r.date}</td><td>{SOURCES[r.source] ?? r.source}</td><td>{r.memo}</td>
                    <td className="num">{r.debit ? amt(r.debit, l.currency) : ""}</td><td className="num">{r.credit ? amt(r.credit, l.currency) : ""}</td>
                    <td className="num">{amt(r.balance, l.currency)}</td></tr>)}
                  <tr><td /><td /><td><b>Closing balance</b></td><td /><td /><td className="num"><b>{amt(l.closing, l.currency)}</b></td></tr>
                </tbody>
              </table></div>
            );
          })()}
        </>
      )}

      {view === "Tax" && !!data && (() => {
        const t = data as Tax;
        return (
          <>
            <div className="kpis">
              <div><b>{money(t.outputTax, t.currency)}</b><span>{t.taxName} collected</span></div>
              <div><b>{money(t.inputTax, t.currency)}</b><span>{t.taxName} paid on costs</span></div>
              <div><b>{money(t.net, t.currency)}</b><span>{t.net >= 0 ? "To pay" : "To claim back"}</span></div>
            </div>
            <div className="scroll"><table>
              <thead><tr><th>Month</th><th className="num">Taxable sales</th><th className="num">Collected</th><th className="num">Paid on costs</th><th className="num">Net</th></tr></thead>
              <tbody>{t.months.map(m => <tr key={m.month}><td>{m.month}</td><td className="num">{amt(m.taxableSales, t.currency)}</td>
                <td className="num">{amt(m.outputTax, t.currency)}</td><td className="num">{amt(m.inputTax, t.currency)}</td><td className="num">{amt(m.net, t.currency)}</td></tr>)}</tbody>
            </table></div>
            <p className="sub" style={{ marginTop: 12 }}>A working figure for the return. Check it with your accountant before filing.</p>
          </>
        );
      })()}

      {view === "Journals" && (
        <>
          <section className="card-lite">
            <h2 style={{ marginTop: 0 }}>New journal</h2>
            <div className="filters">
              <label>Date<input type="date" value={jDate} onChange={e => setJDate(e.target.value)} /></label>
              <label style={{ flex: 1 }}>What it is for<input style={{ width: "100%" }} value={memo} onChange={e => setMemo(e.target.value)} placeholder="December rent" /></label>
            </div>
            <div className="scroll"><table>
              <thead><tr><th>Account</th><th className="num">Debit</th><th className="num">Credit</th><th>Note</th><th /></tr></thead>
              <tbody>
                {lines.map((l, i) => {
                  const set = (k: keyof typeof l, v: string) => setLines(ls => ls.map((x, j) => (j === i ? { ...x, [k]: v } : x)));
                  return (
                    <tr key={i}>
                      <td><select value={l.accountCode} onChange={e => set("accountCode", e.target.value)}>
                        <option value="">Pick an account</option>
                        {accounts.filter(a => a.active).map(a => <option key={a.code} value={a.code}>{a.code} {a.name}</option>)}
                      </select></td>
                      <td className="num"><input inputMode="decimal" value={l.debit} onChange={e => set("debit", e.target.value)} /></td>
                      <td className="num"><input inputMode="decimal" value={l.credit} onChange={e => set("credit", e.target.value)} /></td>
                      <td><input style={{ width: 160 }} value={l.note} onChange={e => set("note", e.target.value)} /></td>
                      <td>{lines.length > 2 && <button className="linkish" onClick={() => setLines(ls => ls.filter((_, j) => j !== i))}>Remove</button>}</td>
                    </tr>
                  );
                })}
                <tr><td><button className="linkish" onClick={() => setLines(ls => [...ls, { accountCode: "", debit: "", credit: "", note: "" }])}>Add a line</button></td>
                  <td className="num"><b>{amt(debit, cur)}</b></td><td className="num"><b>{amt(credit, cur)}</b></td><td colSpan={2} /></tr>
              </tbody>
            </table></div>
            <p>
              <button className="primary" disabled={!memo.trim() || debit === 0 || Math.abs(debit - credit) > 0.001} onClick={saveJournal}>Post journal</button>{" "}
              {debit !== credit && <span className="err">Debits and credits differ by {amt(Math.abs(debit - credit), cur)}</span>}
            </p>
          </section>
          {!!data && (
            <div className="scroll"><table>
              <thead><tr><th>Date</th><th>Type</th><th>Details</th><th>Lines</th><th /></tr></thead>
              <tbody>{(data as Journal[]).map(j => (
                <tr key={j.id}>
                  <td style={{ whiteSpace: "nowrap" }}>{j.date}</td>
                  <td>{SOURCES[j.source] ?? j.source}</td>
                  <td>{j.memo}{j.reversed && <> <span className="pill">Reversed</span></>}</td>
                  <td style={{ fontSize: 14 }}>{j.lines.map((l, i) => (
                    <div key={i}>{l.debit ? "Dr" : "Cr"} {l.accountCode} {l.account} {amt(l.debit || l.credit, j.currency)}</div>
                  ))}</td>
                  <td>{j.source === "manual" && !j.reversed && !j.memo.startsWith("Reverses:") && <button className="linkish" onClick={() => reverse(j.id)}>Reverse</button>}</td>
                </tr>
              ))}</tbody>
            </table></div>
          )}
        </>
      )}

      {view === "Chart of accounts" && (
        <>
          <div className="filters">
            <label>Code<input value={newAcc.code} onChange={e => setNewAcc({ ...newAcc, code: e.target.value })} placeholder="6220" /></label>
            <label>Name<input style={{ width: 220 }} value={newAcc.name} onChange={e => setNewAcc({ ...newAcc, name: e.target.value })} placeholder="Internet" /></label>
            <label>Type<select value={newAcc.type} onChange={e => setNewAcc({ ...newAcc, type: e.target.value })}>
              {["Asset", "Liability", "Equity", "Income", "Expense"].map(t => <option key={t}>{t}</option>)}
            </select></label>
            <button className="primary" disabled={!newAcc.code || !newAcc.name} onClick={addAccount}>Add account</button>
          </div>
          <div className="scroll"><table>
            <thead><tr><th>Code</th><th>Name</th><th>Type</th><th>Posted by the app</th></tr></thead>
            <tbody>{accounts.map(a => <tr key={a.id}><td>{a.code}</td><td>{a.name}</td><td>{a.type}</td><td>{a.system ? "Yes" : ""}</td></tr>)}</tbody>
          </table></div>
        </>
      )}

      {view === "All books" && !!data && (() => {
        const c = data as Consolidated;
        return (
          <>
            <div className="kpis">
              <div><b>{money(c.incomeInr)}</b><span>Franchise income</span></div>
              <div><b>{money(c.expensesInr)}</b><span>Franchise expenses</span></div>
              <div><b className={c.profitInr >= 0 ? "up" : "down"}>{money(c.profitInr)}</b><span>Franchise profit</span></div>
              <div><b>{money(c.intercompanyInr)}</b><span>Royalties netted out</span></div>
            </div>
            <div className="scroll"><table>
              <thead><tr><th>Book</th><th className="num">Income (INR)</th><th className="num">Expenses (INR)</th><th className="num">Profit (INR)</th></tr></thead>
              <tbody>{c.books.map(b => <tr key={b.book}><td>{b.name}</td><td className="num">{money(b.incomeInr)}</td><td className="num">{money(b.expensesInr)}</td>
                <td className="num">{money(b.profitInr)}</td></tr>)}</tbody>
            </table></div>
            <p className="sub" style={{ marginTop: 12 }}>Nepal books converted at the fixed 1.6 NPR per INR. Royalties are income at head office and a cost at outlets, so they cancel out in the franchise totals.</p>
          </>
        );
      })()}
    </>
  );
}
