"use client";
import { Fragment, useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Entry = { kind: string; amount: number; outlet: string; orderNumber: number | null; method: string | null; note: string | null; at: string };
type Card = { id: number; code: string; countryCode: string; currency: string; value: number; balance: number; status: string; soldAt: string; soldBy: string;
  paymentMethod: string; buyerName: string | null; recipientName: string | null; createdAt: string; expiresOn: string | null; entries: Entry[] };
type Summary = { countryCode: string; currency: string; cards: number; sold: number; outstanding: number; spent: number };
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(v).toLocaleString("en-IN")}`;
const KIND: Record<string, string> = { Issued: "Sold", Spent: "Spent", Refunded: "Refund back on card", Voided: "Cancelled" };

/** Every gift card sold at the tills, what's still to be spent (a liability in the accounts), and each card's history. */
export default function GiftCardsPage() {
  const [q, setQ] = useState("");
  const [country, setCountry] = useState("");
  const [data, setData] = useState<{ summary: Summary[]; cards: Card[] } | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const load = useCallback(() => {
    call<{ summary: Summary[]; cards: Card[] }>(`/api/gift-cards?q=${encodeURIComponent(q)}&country=${country}`)
      .then(d => { setData(d); setMsg(null); }).catch(e => { if (!(e instanceof SignedOut)) setMsg(e.message); });
  }, [q, country]);
  useEffect(load, [load]);

  return (
    <>
      <PageHead title="Gift cards" sub="Cards sold, and the money still owed on them."
        help={<>Sold at the till on the phone (POS, &ldquo;Sell a gift card&rdquo;) and spent as a payment method. Money on unspent cards is owed to the holders, so it sits in the accounts as a liability (2500) until it&apos;s spent.</>} />
      {data && <div className="kpis">
        {data.summary.map(s => <div key={s.countryCode}><b>{amt(s.outstanding, s.currency)}</b><span>Unspent in {s.countryCode === "NP" ? "Nepal" : "India"} · {s.cards} cards</span></div>)}
        {data.summary.map(s => <div key={s.countryCode + "s"}><b>{amt(s.spent, s.currency)}</b><span>Spent of {amt(s.sold, s.currency)} sold</span></div>)}
        {data.summary.length === 0 && <div><b>0</b><span>No cards sold yet</span></div>}
      </div>}
      <div className="filters">
        <label>Search<input style={{ width: 240 }} value={q} onChange={e => setQ(e.target.value)} placeholder="Code or name" /></label>
        <label>Country<select value={country} onChange={e => setCountry(e.target.value)}><option value="">Both</option><option value="NP">Nepal</option><option value="IN">India</option></select></label>
      </div>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll"><table>
        <thead><tr><th>Code</th><th>For</th><th>Sold</th><th className="num">Value</th><th className="num">Left</th><th>Status</th><th /></tr></thead>
        <tbody>{data?.cards.map(c => (<Fragment key={c.id}>
          <tr>
            <td style={{ fontFamily: "ui-monospace, monospace", whiteSpace: "nowrap" }}>{c.code}</td>
            <td>{c.recipientName ?? "—"}{c.buyerName ? <span className="sub"> from {c.buyerName}</span> : null}</td>
            <td>{c.soldAt}, {new Date(c.createdAt).toLocaleDateString("en-IN")} by {c.soldBy} ({c.paymentMethod})</td>
            <td className="num">{amt(c.value, c.currency)}</td><td className="num">{amt(c.balance, c.currency)}</td>
            <td><span className="pill">{c.status === "Void" ? "Cancelled" : c.balance === 0 ? "Used up" : "Active"}</span></td>
            <td><button className="linkish" onClick={() => setOpen(open === c.id ? null : c.id)}>{open === c.id ? "Hide" : "History"}</button></td>
          </tr>
          {open === c.id && <tr><td colSpan={7}>{c.entries.map((e, i) => (
            <div key={i} style={{ fontSize: 14 }}>{new Date(e.at).toLocaleString("en-IN")} · {KIND[e.kind] ?? e.kind} {amt(Math.abs(e.amount), c.currency)} at {e.outlet}
              {e.orderNumber ? ` (bill #${e.orderNumber})` : ""}{e.note ? ` · ${e.note}` : ""}</div>
          ))}</td></tr>}
        </Fragment>))}</tbody>
      </table></div>
    </>
  );
}
