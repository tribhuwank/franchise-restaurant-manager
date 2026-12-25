"use client";
import Link from "@ng/ui/link";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Line = { menuItemId: number; name: string; quantity: number; unitPrice: number; amount: number };
type Order = { id: number; code: string; outletId: number; outlet: string; currency: string; customerName: string; phone: string; email: string | null; company: string | null;
  eventDate: string; eventTime: string | null; guests: number; delivery: boolean; address: string | null; notes: string | null; status: string; discountPercent: number;
  deliveryFee: number; subtotal: number; tax: number; taxName: string; total: number; depositDue: number; paid: number; balance: number; cancelReason: string | null;
  createdAt: string; lines: Line[]; payments: { at: string; amount: number; method: string; reference: string | null }[]; daysToGo: number };
type Overview = { orders: Order[]; toQuote: number; upcoming: number; confirmedValueInr: number; deliveredThisMonthInr: number };
type MenuItem = { id: number; name: string; category: string; price: number };
type Prep = { events: { id: number; customerName: string; eventDate: string; guests: number; lines: Line[] }[]; ingredients: { ingredientId: number; name: string; unit: string; quantity: number }[] };

const LABEL: Record<string, string> = { Requested: "To price", Quoted: "Price sent", Accepted: "Accepted", Confirmed: "Confirmed", Delivered: "Balance due", Closed: "Closed", Cancelled: "Cancelled" };
const money = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
const day = (s: string) => new Date(s + "T00:00").toLocaleDateString("en-IN", { weekday: "short", day: "numeric", month: "short" });

/** Catering and bulk orders across outlets: price requests, take deposits, see what the kitchen must prepare. */
export default function CateringOrdersPage() {
  const [ov, setOv] = useState<Overview | null>(null);
  const [filter, setFilter] = useState("open");
  const [id, setId] = useState<number | null>(null);
  const [menu, setMenu] = useState<MenuItem[]>([]);
  const [quote, setQuote] = useState<{ lines: { menuItemId: number; quantity: number }[]; discountPercent: string; deliveryFee: string } | null>(null);
  const [pay, setPay] = useState({ amount: "", method: "Cash", reference: "" });
  const [prep, setPrep] = useState<Prep | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const o = ov?.orders.find(x => x.id === id) ?? null;
  const open = useCallback((x: Order) => {
    setId(x.id);
    setQuote({ lines: x.lines.map(l => ({ menuItemId: l.menuItemId, quantity: l.quantity })), discountPercent: String(x.discountPercent), deliveryFee: String(x.deliveryFee) });
    setPay({ amount: "", method: "Cash", reference: "" });
    call<{ menu: MenuItem[] }>(`/api/shop/outlets/${x.outletId}`).then(s => setMenu(s.menu)).catch(fail);
    call<Prep>(`/api/outlets/${x.outletId}/catering/prep?days=14`).then(setPrep).catch(fail);
  }, []);

  const load = useCallback((keep?: number) => call<Overview>("/api/catering").then(v => {
    setOv(v);
    const pick = v.orders.find(x => x.id === keep) ?? v.orders.find(x => x.status === "Requested") ?? v.orders[0];
    if (pick) open(pick);
  }).catch(fail), [open]);
  useEffect(() => { load(); }, [load]);

  async function act(path: string, body: unknown, done: string, method = "POST") {
    setMsg(null);
    try { await call(path, { method, body: body === undefined ? undefined : JSON.stringify(body) }); setMsg(done); await load(id ?? undefined); return true; }
    catch (e) { fail(e); return false; }
  }
  const shown = (ov?.orders ?? []).filter(x => filter === "all" ? true : filter === "open" ? !["Closed", "Cancelled"].includes(x.status) : x.status === filter);
  const base = o ? `/api/outlets/${o.outletId}/catering/${o.id}` : "";
  const editable = o && ["Requested", "Quoted", "Accepted"].includes(o.status);
  const methods = o?.currency === "NPR" ? ["Cash", "Bank", "eSewa", "Khalti", "Fonepay", "Card"] : ["Cash", "Bank", "UPI", "Card"];

  return (
    <>
      <PageHead title="Catering" sub="Bulk and event orders, from request to delivery."
        help={<>Bulk and event orders from the website (/catering) or taken by phone. Price each request (bulk discount, delivery fee) and the customer accepts on their link; the deposit confirms it and puts it on the kitchen&apos;s prep list. Payments sit in 2600 until delivery, then become sales. Deposit, minimum guests and days&apos; notice are set on <Link href="/settings">Settings</Link>.</>} />
      {ov && <div className="kpis">
        <div><b className={ov.toQuote ? "err" : ""}>{ov.toQuote}</b><span>Waiting for a price</span></div>
        <div><b>{ov.upcoming}</b><span>Confirmed and coming up</span></div>
        <div><b>{money(ov.confirmedValueInr, "INR")}</b><span>Confirmed value</span></div>
        <div><b>{money(ov.deliveredThisMonthInr, "INR")}</b><span>Delivered this month</span></div>
      </div>}
      <div className="chips" style={{ marginBottom: 12 }}>
        {[["open", "Open"], ["Requested", "To price"], ["Confirmed", "Confirmed"], ["Delivered", "Balance due"], ["all", "All"]].map(([k, t]) =>
          <button key={k} className={`chip ${filter === k ? "on" : ""}`} onClick={() => setFilter(k)}>{t}</button>)}
      </div>
      {msg && <p role="status">{msg}</p>}
      <div className="split">
        <div className="scroll"><table>
          <thead><tr><th>Event</th><th>Customer</th><th className="num">Guests</th><th>Status</th><th className="num">Total</th></tr></thead>
          <tbody>
            {shown.length === 0 && <tr><td colSpan={5} className="sub">Nothing here.</td></tr>}
            {shown.map(x => <tr key={x.id} className={`pick ${x.id === id ? "on" : ""}`} onClick={() => open(x)}>
              <td><b>{day(x.eventDate)}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{x.outlet}{x.daysToGo >= 0 && !["Closed", "Cancelled", "Delivered"].includes(x.status) ? ` · in ${x.daysToGo} days` : ""}</div></td>
              <td>{x.customerName}{x.company ? <div className="sub" style={{ margin: 0, fontSize: 13 }}>{x.company}</div> : null}</td>
              <td className="num">{x.guests}</td>
              <td><span className={`pill ${x.status === "Requested" ? "bad" : x.status === "Cancelled" ? "muted" : ""}`}>{LABEL[x.status]}</span></td>
              <td className="num">{money(x.total, x.currency)}{x.balance > 0 && x.paid > 0 ? <div className="sub" style={{ margin: 0, fontSize: 13 }}>{money(x.paid, x.currency)} paid</div> : null}</td>
            </tr>)}
          </tbody>
        </table></div>

        {o && <div className="card lead">
          <div style={{ display: "flex", justifyContent: "space-between", gap: 12 }}>
            <div><h2 style={{ margin: 0 }}>{o.customerName}</h2>
              <div className="sub" style={{ margin: 0 }}>{o.phone}{o.email ? ` · ${o.email}` : ""}{o.company ? ` · ${o.company}` : ""}</div></div>
            <span className="pill" style={{ alignSelf: "flex-start" }}>{LABEL[o.status]}</span>
          </div>
          <p style={{ margin: "10px 0" }}><b>{day(o.eventDate)}{o.eventTime ? `, ${o.eventTime.slice(0, 5)}` : ""}</b> · {o.guests} guests · {o.outlet} · {o.delivery ? `deliver to ${o.address}` : "collection"}</p>
          {o.notes && <p style={{ fontStyle: "italic" }}>&ldquo;{o.notes}&rdquo;</p>}
          {o.cancelReason && <p className="err">Cancelled: {o.cancelReason}</p>}
          <p className="sub" style={{ margin: 0 }}>Customer link: <a href={`/catering/${o.code}`} target="_blank" rel="noreferrer">/catering/{o.code}</a> (send it by SMS or WhatsApp)</p>

          <h3>{editable ? "Price" : "Order"}</h3>
          {editable && quote ? <>
            {quote.lines.map((l, i) => <div key={i} style={{ display: "flex", gap: 8, alignItems: "center", marginBottom: 6 }}>
              <select value={l.menuItemId} aria-label="Dish" onChange={e => setQuote({ ...quote, lines: quote.lines.map((x, k) => k === i ? { ...x, menuItemId: Number(e.target.value) } : x) })} style={{ flex: 1 }}>
                {menu.map(m => <option key={m.id} value={m.id}>{m.name} · {money(m.price, o.currency)}</option>)}
              </select>
              <input inputMode="numeric" value={l.quantity} aria-label="Portions" style={{ width: 80 }}
                onChange={e => setQuote({ ...quote, lines: quote.lines.map((x, k) => k === i ? { ...x, quantity: Number(e.target.value.replace(/\D/g, "")) || 0 } : x) })} />
              <button className="linkish" onClick={() => setQuote({ ...quote, lines: quote.lines.filter((_, k) => k !== i) })}>✕</button>
            </div>)}
            <button className="linkish" onClick={() => menu[0] && setQuote({ ...quote, lines: [...quote.lines, { menuItemId: menu[0].id, quantity: o.guests }] })}>+ Add a dish</button>
            <div className="filters" style={{ margin: "10px 0" }}>
              <label>Bulk discount %<input inputMode="decimal" value={quote.discountPercent} onChange={e => setQuote({ ...quote, discountPercent: e.target.value })} /></label>
              {o.delivery && <label>Delivery fee<input inputMode="decimal" value={quote.deliveryFee} onChange={e => setQuote({ ...quote, deliveryFee: e.target.value })} /></label>}
            </div>
            <button onClick={() => act(`${base}/quote`, { lines: quote.lines.filter(l => l.quantity > 0), discountPercent: Number(quote.discountPercent) || 0, deliveryFee: Number(quote.deliveryFee) || 0 },
              "Price saved. Send the customer their link.", "PUT")}>{o.status === "Requested" ? "Send price" : "Update price"}</button>
            {o.status === "Accepted" && <span className="sub"> Changing the price asks the customer to accept again.</span>}
          </> : <table><tbody>{o.lines.map(l => <tr key={l.menuItemId}><td>{l.quantity} × {l.name}</td><td className="num">{money(l.amount, o.currency)}</td></tr>)}</tbody></table>}

          <div className="card-lite">
            <div className="sum"><span>Before {o.taxName}{o.discountPercent ? ` (after ${o.discountPercent}% off)` : ""}</span><b>{money(o.subtotal, o.currency)}</b></div>
            <div className="sum"><span>{o.taxName}</span><b>{money(o.tax, o.currency)}</b></div>
            <div className="sum"><span>Total</span><b>{money(o.total, o.currency)}</b></div>
            <div className="sum"><span>Deposit</span><b>{money(o.depositDue, o.currency)}</b></div>
            <div className="sum"><span>Paid</span><b>{money(o.paid, o.currency)}</b></div>
            {o.payments.map((p, i) => <div key={i} className="sub" style={{ margin: 0, fontSize: 13 }}>{new Date(p.at).toLocaleDateString("en-IN")} · {p.method} {money(p.amount, o.currency)}{p.reference ? ` · ${p.reference}` : ""}</div>)}
          </div>

          {["Quoted", "Accepted", "Confirmed", "Delivered"].includes(o.status) && o.balance > 0 && <div className="filters">
            <label>Payment received<input inputMode="decimal" value={pay.amount} placeholder={String(o.paid < o.depositDue ? o.depositDue - o.paid : o.balance)} onChange={e => setPay({ ...pay, amount: e.target.value })} /></label>
            <label>How<select value={pay.method} onChange={e => setPay({ ...pay, method: e.target.value })}>{methods.map(m => <option key={m}>{m}</option>)}</select></label>
            <label>Reference<input value={pay.reference} onChange={e => setPay({ ...pay, reference: e.target.value })} /></label>
            <button onClick={() => act(`${base}/payments`, { amount: Number(pay.amount) || (o.paid < o.depositDue ? o.depositDue - o.paid : o.balance), method: pay.method, reference: pay.reference || null }, "Payment recorded.")}>Record</button>
          </div>}
          <div style={{ display: "flex", gap: 10, marginTop: 12 }}>
            {o.status === "Confirmed" && <button onClick={() => act(`${base}/delivered`, undefined, "Marked delivered.")}>Mark delivered</button>}
            {!["Delivered", "Closed", "Cancelled"].includes(o.status) && <button className="linkish" onClick={() => { const r = window.prompt("Why is it cancelled?"); if (r) act(`${base}/cancel`, { reason: r }, "Cancelled."); }}>Cancel order</button>}
          </div>

          {prep && prep.events.length > 0 && <>
            <h3>{o.outlet}: kitchen prep for confirmed events (14 days)</h3>
            {prep.events.map(e => <div key={e.id} className="sub" style={{ margin: 0 }}>{day(e.eventDate)} · {e.customerName} · {e.guests} guests: {e.lines.map(l => `${l.quantity} ${l.name}`).join(", ")}</div>)}
            <table style={{ marginTop: 8 }}><thead><tr><th>Ingredient</th><th className="num">Needed</th></tr></thead>
              <tbody>{prep.ingredients.map(i => <tr key={i.ingredientId}><td>{i.name}</td><td className="num">{i.quantity.toLocaleString("en-IN", { maximumFractionDigits: 3 })} {i.unit}</td></tr>)}</tbody></table>
          </>}
        </div>}
      </div>
    </>
  );
}
