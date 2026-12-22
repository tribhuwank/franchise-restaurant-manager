"use client";
import { Fragment, useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Entry = { kind: string; amount: number; balanceAfter: number; outlet: string | null; orderNumber: number | null; method: string | null; note: string | null; at: string };
type Wallet = { customerId: number; currency: string; balance: number; entries: Entry[] };
type Row = { id: number; name: string | null; phone: string; countryCode: string; walletBalance: number; last: string | null };
type Summary = { countryCode: string; currency: string; wallets: number; balances: number; toppedUp: number; spent: number; cashback: number };
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
const cur = (cc: string) => (cc === "NP" ? "NPR" : "INR");
const KIND: Record<string, string> = { TopUp: "Top-up", Spent: "Spent", Refund: "Refund in", Cashback: "Cashback", Adjustment: "Adjustment" };

/** Members' Nepali Grains wallets: what's owed to them in total (a liability in the accounts), and each wallet's history. */
export default function WalletsPage() {
  const [q, setQ] = useState("");
  const [data, setData] = useState<{ summary: Summary[]; wallets: Row[] } | null>(null);
  const [open, setOpen] = useState<Wallet | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const load = useCallback(() => {
    call<{ summary: Summary[]; wallets: Row[] }>(`/api/wallets?q=${encodeURIComponent(q)}`)
      .then(d => { setData(d); setMsg(null); }).catch(e => { if (!(e instanceof SignedOut)) setMsg(e.message); });
  }, [q]);
  useEffect(load, [load]);
  const toggle = (id: number) => open?.customerId === id ? setOpen(null)
    : call<Wallet>(`/api/wallets/${id}`).then(setOpen).catch(e => setMsg(e.message));

  return (
    <>
      <PageHead title="Wallets" sub="Money members have topped up and spent."
        help={<>Loyalty members top up at the till (cash, card, eSewa, Khalti, Fonepay or UPI) and pay from the wallet at the till, at the table or online. It&apos;s closed loop: no cash-out and no sending to others. Balances are owed to members, so they sit in the accounts as a liability (2510); cashback is a cost (6120). Confirm the RBI/NRB position with your accountant or lawyer before launch.</>} />
      {data && <div className="kpis">
        {data.summary.map(s => <div key={s.countryCode}><b>{amt(s.balances, s.currency)}</b><span>Owed to members in {s.countryCode === "NP" ? "Nepal" : "India"} · {s.wallets} wallets</span></div>)}
        {data.summary.map(s => <div key={s.countryCode + "t"}><b>{amt(s.toppedUp, s.currency)}</b><span>Topped up · {amt(s.spent, s.currency)} spent · {amt(s.cashback, s.currency)} cashback</span></div>)}
        {data.summary.length === 0 && <div><b>0</b><span>No wallets used yet</span></div>}
      </div>}
      <div className="filters">
        <label>Search<input style={{ width: 240 }} value={q} onChange={e => setQ(e.target.value)} placeholder="Phone or name" /></label>
      </div>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll"><table>
        <thead><tr><th>Member</th><th>Phone</th><th>Country</th><th className="num">Balance</th><th>Last used</th><th /></tr></thead>
        <tbody>{data?.wallets.map(w => (<Fragment key={w.id}>
          <tr>
            <td>{w.name ?? "—"}</td><td>{w.phone}</td><td>{w.countryCode === "NP" ? "Nepal" : "India"}</td>
            <td className="num">{amt(w.walletBalance, cur(w.countryCode))}</td>
            <td>{w.last ? new Date(w.last).toLocaleString("en-IN") : "—"}</td>
            <td><button className="linkish" onClick={() => toggle(w.id)}>{open?.customerId === w.id ? "Hide" : "History"}</button></td>
          </tr>
          {open?.customerId === w.id && <tr><td colSpan={6}>{open.entries.map((e, i) => (
            <div key={i} style={{ fontSize: 14 }}>{new Date(e.at).toLocaleString("en-IN")} · {KIND[e.kind] ?? e.kind} {amt(Math.abs(e.amount), open.currency)}
              {e.method ? ` by ${e.method}` : ""}{e.outlet ? ` at ${e.outlet}` : ""}{e.orderNumber ? ` (bill #${e.orderNumber})` : ""} · balance {amt(e.balanceAfter, open.currency)}</div>
          ))}</td></tr>}
        </Fragment>))}</tbody>
      </table></div>
    </>
  );
}
