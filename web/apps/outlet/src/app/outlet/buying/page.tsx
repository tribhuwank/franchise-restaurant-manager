"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { dayLabel, Empty, Loading, money2, PageHead, Pill, Sheet, Tabs, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Po = { id: number; ingredient: string; unit: string; supplier: string; orderedAt: string; expectedAt: string; receivedAt: string | null; ordered: number;
  received: number | null; invoiced: number | null; orderPrice: number | null; invoicePrice: number | null; orderCost: number | null; invoiceTotal: number | null;
  invoiceNumber: string | null; receiveNote: string | null; status: string; issues: string[] };
type Vendor = { supplierId: number | null; supplier: string; leadDays: number; orders: number; delivered: number; onTime: number; onTimePercent: number | null;
  averageLateDays: number | null; fillPercent: number | null; invoiceIssues: number; spend: number };
type Spike = { ingredientId: number; ingredient: string; unit: string; supplier: string; oldPrice: number; newPrice: number; changePercent: number; at: string; dishes: string[] };
type View = { currency: string; days: number; orders: Po[]; vendors: Vendor[]; spikes: Spike[]; toCheck: number; late: number };

const TABS = ["Orders & matching", "Vendor record", "Price rises"] as const;
const tone = (s: string) => s === "Matched" ? "ok" : s === "Check" || s === "Late" ? "bad" : s === "Waiting for invoice" ? "warn" : "info";

/** Buying: each delivery matched three ways (order, goods received, vendor invoice), how reliable each vendor is, and supplier prices that jumped. */
export default function BuyingPage() {
  const { outletId: id } = useOutletScope();
  const view = useLoad<View>(id ? `/api/outlets/${id}/procurement?days=90` : null);
  const toast = useToast();
  const [tab, setTab] = useState<(typeof TABS)[number]>("Orders & matching");
  const [receive, setReceive] = useState<Po | null>(null);
  const [invoice, setInvoice] = useState<Po | null>(null);
  const v = view.data;
  if (!id || !v) return view.error ? <Empty icon="TriangleAlert" title="Buying didn't load">{view.error}</Empty> : <Loading />;
  const cur = v.currency;
  return (
    <>
      <PageHead title="Buying & suppliers" sub="Every delivery is checked three ways: what you ordered, what came in, and what the vendor billed. Order new stock from Kitchen & stock." />
      <div className="o-kpis">
        <div className={v.toCheck ? "bad" : "good"}><span>To check</span><b>{v.toCheck}</b><small>order, delivery and bill don&apos;t agree</small></div>
        <div className={v.late ? "bad" : ""}><span>Late deliveries</span><b>{v.late}</b><small>past the vendor&apos;s lead time</small></div>
        <div><span>Waiting for invoice</span><b>{v.orders.filter(o => o.status === "Waiting for invoice").length}</b><small>delivered, no bill yet</small></div>
        <div className={v.spikes.length ? "bad" : ""}><span>Price rises</span><b>{v.spikes.length}</b><small>10% or more in 30 days</small></div>
      </div>
      <Tabs tabs={TABS} value={tab} onChange={setTab} label="Buying" counts={{ "Orders & matching": v.toCheck, "Price rises": v.spikes.length }} />
      {tab === "Orders & matching" && (v.orders.length === 0 ? <Empty icon="Truck" title="No orders in the last 90 days">Order stock under Kitchen &amp; stock.</Empty> :
        <section className="o-card"><div className="o-scroll"><table className="o-table">
          <thead><tr><th>Item</th><th>Vendor</th><th className="num">Ordered</th><th className="num">Received</th><th className="num">Invoiced</th><th className="num">Price ordered / billed</th><th>Status</th><th></th></tr></thead>
          <tbody>{v.orders.map(o => (
            <tr key={o.id}>
              <td><b>{o.ingredient}</b><small>Ordered {dayLabel(o.orderedAt)} · due {dayLabel(o.expectedAt)}</small></td>
              <td>{o.supplier}{o.invoiceNumber && <small>Invoice {o.invoiceNumber}</small>}</td>
              <td className="num">{o.ordered} {o.unit}</td>
              <td className="num">{o.received ?? "–"}{o.receiveNote && <small>{o.receiveNote}</small>}</td>
              <td className="num">{o.invoiced ?? "–"}</td>
              <td className="num">{money2(o.orderPrice, cur)} / {o.invoicePrice == null ? "–" : money2(o.invoicePrice, cur)}</td>
              <td><Pill tone={tone(o.status)}>{o.status}</Pill>{o.issues.map(i => <small key={i} style={{ color: "var(--bad)" }}>{i}</small>)}</td>
              <td className="num">
                {(o.status === "On the way" || o.status === "Late") && <button type="button" className="o-btn small" onClick={() => setReceive(o)}>Goods in</button>}
                {o.received != null && o.supplier !== "Central kitchen" && <button type="button" className="o-btn small" onClick={() => setInvoice(o)}>{o.invoiceNumber ? "Fix invoice" : "Add invoice"}</button>}
              </td>
            </tr>))}</tbody></table></div></section>)}
      {tab === "Vendor record" && (v.vendors.length === 0 ? <Empty icon="Truck" title="No vendor history yet" /> :
        <section className="o-card"><div className="o-scroll"><table className="o-table">
          <thead><tr><th>Vendor</th><th className="num">Orders</th><th className="num">On time</th><th className="num">Avg late</th><th className="num">Delivered in full</th><th className="num">Bill problems</th><th className="num">Spend</th></tr></thead>
          <tbody>{v.vendors.map(x => (
            <tr key={x.supplier}><td><b>{x.supplier}</b><small>Promises {x.leadDays} day{x.leadDays === 1 ? "" : "s"}</small></td>
              <td className="num">{x.delivered}/{x.orders}</td>
              <td className="num">{x.onTimePercent == null ? "–" : <Pill tone={x.onTimePercent >= 90 ? "ok" : x.onTimePercent >= 75 ? "warn" : "bad"}>{x.onTimePercent}%</Pill>}</td>
              <td className="num">{x.averageLateDays ? `${x.averageLateDays} days` : "–"}</td>
              <td className="num">{x.fillPercent == null ? "–" : `${x.fillPercent}%`}</td>
              <td className="num">{x.invoiceIssues || "–"}</td>
              <td className="num">{money2(x.spend, cur)}</td></tr>))}</tbody></table></div></section>)}
      {tab === "Price rises" && (v.spikes.length === 0 ? <Empty icon="TrendingUp" title="No big price rises">Rises of 10% or more in the last 30 days show here with the dishes they hit.</Empty> :
        <div className="o-list">{v.spikes.map(s => (
          <div key={`${s.supplier}${s.ingredientId}`} className="o-item urgent"><Icon name="TrendingUp" />
            <div><b>{s.ingredient} up {s.changePercent}% at {s.supplier}</b>
              <small>{money2(s.oldPrice, cur)} → {money2(s.newPrice, cur)} per {s.unit} on {dayLabel(s.at)}. Dishes: {s.dishes.length ? s.dishes.join(", ") : "none on the menu"}.</small></div>
            <a className="o-btn small" href="/outlet/menu-profit">Check dish profit</a></div>))}</div>)}
      {receive && <ReceiveSheet po={receive} outletId={id} onClose={() => setReceive(null)} onDone={() => { setReceive(null); view.reload(); toast.show("Goods in recorded and stock updated"); }} />}
      {invoice && <InvoiceSheet po={invoice} outletId={id} cur={cur} onClose={() => setInvoice(null)} onDone={() => { setInvoice(null); view.reload(); toast.show("Invoice saved"); }} />}
      {toast.node}
    </>
  );
}

function ReceiveSheet({ po, outletId, onClose, onDone }: { po: Po; outletId: number; onClose: () => void; onDone: () => void }) {
  const [qty, setQty] = useState(String(po.ordered));
  const [note, setNote] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const save = () => call(`/api/outlets/${outletId}/purchase-orders/${po.id}/receive`, { method: "POST", body: JSON.stringify({ quantity: Number(qty), note: note || null }) })
    .then(onDone).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={`Goods in: ${po.ingredient}`} onClose={onClose}>
      <div className="o-form">
        <label>Quantity that came in ({po.unit}), ordered {po.ordered}<input inputMode="decimal" value={qty} onChange={e => setQty(e.target.value)} /></label>
        <label>Remark (optional)<input value={note} maxLength={200} onChange={e => setNote(e.target.value)} placeholder="2 crates short, one bag torn" /></label>
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={save}><Icon name="Check" size={18} />Record goods in</button>
      </div>
    </Sheet>
  );
}

function InvoiceSheet({ po, outletId, cur, onClose, onDone }: { po: Po; outletId: number; cur: string; onClose: () => void; onDone: () => void }) {
  const [f, setF] = useState({ number: po.invoiceNumber ?? "", quantity: String(po.invoiced ?? po.received ?? po.ordered), unitPrice: String(po.invoicePrice ?? po.orderPrice ?? "") });
  const [err, setErr] = useState<string | null>(null);
  const save = () => call(`/api/outlets/${outletId}/purchase-orders/${po.id}/invoice`, { method: "POST",
    body: JSON.stringify({ number: f.number, quantity: Number(f.quantity), unitPrice: Number(f.unitPrice) }) }).then(onDone).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={`Vendor invoice: ${po.ingredient}`} onClose={onClose}>
      <div className="o-form">
        <label>Invoice number<input value={f.number} maxLength={40} onChange={e => setF({ ...f, number: e.target.value })} /></label>
        <label>Quantity billed ({po.unit}), {po.received} came in<input inputMode="decimal" value={f.quantity} onChange={e => setF({ ...f, quantity: e.target.value })} /></label>
        <label>Price per {po.unit}, ordered at {money2(po.orderPrice, cur)}<input inputMode="decimal" value={f.unitPrice} onChange={e => setF({ ...f, unitPrice: e.target.value })} /></label>
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={save}>Save and match</button>
      </div>
    </Sheet>
  );
}
