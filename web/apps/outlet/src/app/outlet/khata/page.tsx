"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, money2, PageHead, Pill, Sheet, Toggle, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Account = { id: number; name: string; phone: string; note: string | null; limit: number; balance: number; available: number; active: boolean; currency: string;
  oldestUnpaidAt: string | null; daysOwing: number; lastPaidAt: string | null; remindedAt: string | null };
type Book = { currency: string; owed: number; owing: number; overdue: number; overdueAfterDays: number; paidThisMonth: number; accounts: Account[] };
type Entry = { id: number; kind: string; amount: number; balanceAfter: number; orderId: number | null; orderNumber: number | null; method: string | null; reference: string | null;
  note: string | null; at: string; miti: string | null; by: string | null };
type Statement = { account: Account; entries: Entry[]; reminder: string; canText: boolean };
type T = ReturnType<typeof useToast>;

const KIND: Record<string, string> = { Opening: "Owed from before", Bill: "Bill", Payment: "Paid", Refund: "Refund", WrittenOff: "Written off" };

/** Regular customers who pay later: who owes what, for how long, and taking their payments. */
export default function KhataPage() {
  const { outletId: id, outlet, unlinked, manager } = useOutletScope();
  const book = useLoad<Book>(id ? `/api/outlets/${id}/khata` : null);
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<number | null>(null);
  const [adding, setAdding] = useState(false);
  const toast = useToast();
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = book.data;
  if (!id || !b) return book.error ? <p className="err">{book.error}</p> : <Loading what="Loading the khata" />;
  const cur = b.currency, words = q.trim().toLowerCase();
  const list = b.accounts.filter(a => !words || a.name.toLowerCase().includes(words) || a.phone.includes(words));

  return (
    <>
      <PageHead title="Khata (credit)" sub="Regulars and offices who eat now and pay later, each with a limit you set.">
        {manager && <button type="button" className="o-btn primary" onClick={() => setAdding(true)}><Icon name="Plus" size={16} />Open a khata</button>}
      </PageHead>
      <div className="o-kpis">
        <div><span>Owed to you</span><b>{money(b.owed, cur)}</b><small>by {b.owing} customer{b.owing === 1 ? "" : "s"}</small></div>
        <div className={b.overdue > 0 ? "bad" : ""}><span>Late</span><b>{money(b.overdue, cur)}</b><small>unpaid for over {b.overdueAfterDays} days</small></div>
        <div className="good"><span>Paid back this month</span><b>{money(b.paidThisMonth, cur)}</b><small>cash, QR, bank and wallets</small></div>
      </div>
      <section className="o-card">
        <div className="o-card-head">
          <div><h2>Customers</h2><p>Tap one for the statement, a payment or a reminder.</p></div>
          {b.accounts.length > 0 && <input className="o-input" style={{ width: 200 }} value={q} onChange={e => setQ(e.target.value)} placeholder="Name or phone" aria-label="Find a customer" />}
        </div>
        {list.length === 0 ? <Empty icon="NotebookPen" title={b.accounts.length ? "No khata matches" : "No khata yet"}>{b.accounts.length ? "Try another name or number."
          : "Open one for a regular customer or a nearby office. Then choose Khata when you take their payment."}</Empty> : (
          <div className="o-scroll"><table className="o-table stack">
            <thead><tr><th>Customer</th><th>Oldest unpaid</th><th className="hide-sm">Last paid</th><th className="num">Limit</th><th className="num">Owes</th></tr></thead>
            <tbody>{list.map(a => (
              <tr key={a.id} className="click" onClick={() => setOpen(a.id)}>
                <td><b>{a.name}</b><small>{a.phone}{a.note ? ` · ${a.note}` : ""}</small></td>
                <td>{a.balance <= 0 ? <Pill tone="ok">Clear</Pill> : <Pill tone={a.daysOwing > b.overdueAfterDays ? "bad" : "mute"}>{a.daysOwing === 0 ? "Today" : `${a.daysOwing} day${a.daysOwing === 1 ? "" : "s"}`}</Pill>}{!a.active && <> <Pill tone="mute">Closed</Pill></>}</td>
                <td className="hide-sm">{a.lastPaidAt ? when(a.lastPaidAt) : "Not yet"}</td>
                <td className="num">{money(a.limit, cur)}</td>
                <td className="num"><b>{money2(a.balance, cur)}</b></td>
              </tr>))}</tbody>
          </table></div>
        )}
      </section>
      {adding && <OpenSheet outletId={id} cur={cur} onClose={() => setAdding(false)} onDone={() => { setAdding(false); toast.show("Khata opened"); book.reload(); }} toast={toast} />}
      {open !== null && <StatementSheet key={open} outletId={id} id={open} country={outlet?.countryCode ?? "NP"} onClose={() => setOpen(null)} onChanged={book.reload} toast={toast} />}
      {toast.node}
    </>
  );
}

function OpenSheet({ outletId, cur, onClose, onDone, toast }: { outletId: number; cur: string; onClose: () => void; onDone: () => void; toast: T }) {
  const [f, setF] = useState({ name: "", phone: "", limit: "", note: "", opening: "" });
  const [busy, setBusy] = useState(false);
  const save = async () => {
    setBusy(true);
    try {
      await call(`/api/outlets/${outletId}/khata`, { method: "POST", body: JSON.stringify({ name: f.name, phone: f.phone, limit: Number(f.limit), note: f.note || null, opening: Number(f.opening || 0) }) });
      onDone();
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  return (
    <Sheet title="Open a khata" onClose={onClose}>
      <div className="o-form">
        <label>Name<input autoFocus value={f.name} maxLength={80} onChange={e => setF({ ...f, name: e.target.value })} placeholder="Himal Trading office" /></label>
        <label>Mobile number<input inputMode="tel" value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} placeholder="98XXXXXXXX" /></label>
        <div className="row">
          <label>Limit ({cur})<input inputMode="decimal" value={f.limit} onChange={e => setF({ ...f, limit: e.target.value })} placeholder="5000" /></label>
          <label>Owed already ({cur})<input inputMode="decimal" value={f.opening} onChange={e => setF({ ...f, opening: e.target.value })} placeholder="0" /></label>
        </div>
        <span className="hint">The till refuses a bill that would go over the limit. Put what they owe in your old paper khata under “Owed already”.</span>
        <label>Note (optional)<input value={f.note} maxLength={200} onChange={e => setF({ ...f, note: e.target.value })} placeholder="Pays on the 1st" /></label>
        <button type="button" className="o-btn primary big" disabled={busy || !f.name.trim() || !f.phone.trim() || f.limit === "" || !(Number(f.limit) >= 0)} onClick={save}>Open the khata</button>
      </div>
    </Sheet>
  );
}

function StatementSheet({ outletId, id, country, onClose, onChanged, toast }: { outletId: number; id: number; country: string; onClose: () => void; onChanged: () => void; toast: T }) {
  const url = `/api/outlets/${outletId}/khata/${id}`;
  const { manager } = useOutletScope();
  const st = useLoad<Statement>(url);
  const [mode, setMode] = useState<"pay" | "edit" | "write-off" | null>(null);
  const [amount, setAmount] = useState("");
  const [method, setMethod] = useState("Cash");
  const [text, setText] = useState("");
  const [edit, setEdit] = useState<{ name: string; phone: string; limit: string; note: string; active: boolean } | null>(null);
  const [busy, setBusy] = useState(false);
  const s = st.data;
  if (!s) return <Sheet title="Khata" onClose={onClose}>{st.error ? <p className="err">{st.error}</p> : <Loading />}</Sheet>;
  const a = s.account, cur = a.currency;
  const methods = country === "IN" ? ["Cash", "UPI", "Card", "Bank", "Cheque"] : ["Cash", "QR", "eSewa", "Khalti", "Fonepay", "Card", "Bank", "Cheque"];
  const send = async (path: string, verb: string, body: object | undefined, done: string) => {
    setBusy(true);
    try {
      st.setData(await call<Statement>(url + path, { method: verb, body: body && JSON.stringify(body) }));
      toast.show(done); setMode(null); setAmount(""); setText(""); onChanged();
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  const print = () => {
    const w = window.open("", "_blank", "width=720,height=800");
    if (!w) return;
    const esc = (x: string) => x.replace(/[<&]/g, c => c === "<" ? "&lt;" : "&amp;");
    w.document.write(`<title>Khata</title><style>body{font:14px sans-serif;margin:24px}table{width:100%;border-collapse:collapse}td,th{border-bottom:1px solid #ccc;padding:6px;text-align:left}.n{text-align:right}</style>
      <h2>${esc(a.name)} (${esc(a.phone)})</h2><p>Owes ${esc(money2(a.balance, cur))}</p><table><tr><th>Date</th><th>What</th><th class="n">Amount</th><th class="n">Balance</th></tr>${s.entries.slice().reverse().map(e =>
      `<tr><td>${esc(e.miti ?? when(e.at))}</td><td>${esc(KIND[e.kind] ?? e.kind)}${e.orderNumber ? ` #${e.orderNumber}` : ""}</td><td class="n">${esc(money2(e.amount, cur))}</td><td class="n">${esc(money2(e.balanceAfter, cur))}</td></tr>`).join("")}</table>`);
    w.document.close(); w.focus(); w.print();
  };
  const phone = a.phone.replace(/\D/g, "");
  const whatsapp = `https://wa.me/${phone.length === 10 ? (country === "IN" ? "91" : "977") : ""}${phone}?text=${encodeURIComponent(s.reminder)}`;

  return (
    <Sheet title={a.name} onClose={onClose} wide>
      <div className="o-kpis" style={{ margin: 0 }}>
        <div className={a.balance > 0 ? "bad" : "good"}><span>Owes</span><b>{money2(a.balance, cur)}</b><small>{a.balance > 0 ? a.daysOwing === 0 ? "oldest bill today" : `oldest bill ${a.daysOwing} day${a.daysOwing === 1 ? "" : "s"} ago` : "all clear"}</small></div>
        <div><span>Can still take</span><b>{money(Math.max(0, a.available), cur)}</b><small>limit {money(a.limit, cur)}</small></div>
      </div>
      {!mode && (
        <div className="o-head-actions">
          {a.balance > 0 && <button type="button" className="o-btn primary" onClick={() => { setMode("pay"); setAmount(String(a.balance)); }}><Icon name="Banknote" size={16} />Take a payment</button>}
          {a.balance > 0 && <a className="o-btn" href={whatsapp} target="_blank" rel="noreferrer"><Icon name="MessageCircle" size={16} />Remind on WhatsApp</a>}
          {a.balance > 0 && s.canText && <button type="button" className="o-btn" disabled={busy} onClick={() => send("/remind", "POST", undefined, "Reminder sent")}><Icon name="Send" size={16} />Text a reminder</button>}
          <button type="button" className="o-btn" onClick={print}><Icon name="Printer" size={16} />Print</button>
          {manager && <button type="button" className="o-btn" onClick={() => { setMode("edit"); setEdit({ name: a.name, phone: a.phone, limit: String(a.limit), note: a.note ?? "", active: a.active }); }}><Icon name="Pencil" size={16} />Change</button>}
          {manager && a.balance > 0 && <button type="button" className="o-btn danger" onClick={() => { setMode("write-off"); setAmount(String(a.balance)); }}>Write off</button>}
        </div>
      )}
      {mode === "pay" && (
        <div className="o-form">
          <div className="o-field">Paid by<div className="o-choice">{methods.map(m => <button key={m} type="button" aria-pressed={method === m} onClick={() => setMethod(m)}>{m === "QR" ? "Our QR" : m}</button>)}</div></div>
          <div className="row">
            <label>Amount ({cur})<input inputMode="decimal" value={amount} onChange={e => setAmount(e.target.value)} /></label>
            {method !== "Cash" && <label>Transaction or cheque number<input value={text} maxLength={60} onChange={e => setText(e.target.value)} /></label>}
          </div>
          <span className="hint">{method === "Cash" ? "Put the cash in the drawer: it's added to what the drawer should hold." : "Check the money has arrived before you save this."}</span>
          <div className="o-head-actions"><button type="button" className="o-btn primary" disabled={busy || !(Number(amount) > 0)} onClick={() => send("/payments", "POST", { amount: Number(amount), method, reference: method === "Cash" ? null : text || null }, "Payment saved")}>Save the payment</button>
            <button type="button" className="o-btn" onClick={() => setMode(null)}>Cancel</button></div>
        </div>
      )}
      {mode === "write-off" && (
        <div className="o-form">
          <div className="row"><label>Amount ({cur})<input inputMode="decimal" value={amount} onChange={e => setAmount(e.target.value)} /></label>
            <label>Why?<input value={text} maxLength={200} onChange={e => setText(e.target.value)} placeholder="Moved away" /></label></div>
          <span className="hint">You stop asking for this money. It goes into Accounts as a bad debt and can&apos;t be undone.</span>
          <div className="o-head-actions"><button type="button" className="o-btn danger" disabled={busy || !(Number(amount) > 0) || !text.trim()} onClick={() => send("/write-off", "POST", { amount: Number(amount), reason: text }, "Written off")}>Write it off</button>
            <button type="button" className="o-btn" onClick={() => setMode(null)}>Cancel</button></div>
        </div>
      )}
      {mode === "edit" && edit && (
        <div className="o-form">
          <div className="row"><label>Name<input value={edit.name} maxLength={80} onChange={e => setEdit({ ...edit, name: e.target.value })} /></label>
            <label>Mobile number<input inputMode="tel" value={edit.phone} onChange={e => setEdit({ ...edit, phone: e.target.value })} /></label>
            <label>Limit ({cur})<input inputMode="decimal" value={edit.limit} onChange={e => setEdit({ ...edit, limit: e.target.value })} /></label></div>
          <label>Note<input value={edit.note} maxLength={200} onChange={e => setEdit({ ...edit, note: e.target.value })} /></label>
          <Toggle on={edit.active} label="Can add new bills" help="Switch it off to stop new credit. What's owed stays." onChange={on => setEdit({ ...edit, active: on })} />
          <div className="o-head-actions"><button type="button" className="o-btn primary" disabled={busy} onClick={() => send("", "PUT", { ...edit, limit: Number(edit.limit), note: edit.note || null }, "Saved")}>Save</button>
            <button type="button" className="o-btn" onClick={() => setMode(null)}>Cancel</button></div>
        </div>
      )}
      {s.entries.length === 0 ? <Empty icon="Receipt" title="Nothing on this khata yet">Choose Khata when you take their next payment.</Empty> : (
        <div className="o-scroll"><table className="o-table">
          <thead><tr><th>Date</th><th>What</th><th className="num">Amount</th><th className="num">Balance</th></tr></thead>
          <tbody>{s.entries.map(e => (
            <tr key={e.id}><td>{e.miti ?? when(e.at)}<small>{when(e.at)}</small></td>
              <td>{KIND[e.kind] ?? e.kind}{e.orderNumber ? ` #${e.orderNumber}` : ""}{e.method ? ` by ${e.method === "QR" ? "our QR" : e.method}` : ""}<small>{[e.reference, e.kind === "Bill" ? null : e.note, e.by].filter(Boolean).join(" · ")}</small></td>
              <td className="num" style={{ color: e.amount < 0 ? "var(--ok)" : undefined }}>{e.amount < 0 ? "−" : "+"}{money2(Math.abs(e.amount), cur)}</td><td className="num">{money2(e.balanceAfter, cur)}</td></tr>))}</tbody>
        </table></div>
      )}
    </Sheet>
  );
}
