"use client";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { rupees, shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

type Quote = { code: string; outlet: string; outletPhone: string | null; currency: string; customerName: string; eventDate: string; eventTime: string | null; guests: number;
  delivery: boolean; address: string | null; status: string; discountPercent: number; deliveryFee: number; subtotal: number; tax: number; taxName: string; total: number;
  depositDue: number; paid: number; lines: { menuItemId: number; name: string; quantity: number; unitPrice: number; amount: number }[] };

const STEP: Record<string, string> = {
  Requested: "We have your request and will send a price soon.",
  Quoted: "Here is your price. Accept it, then pay the deposit to confirm.",
  Accepted: "Thank you for accepting. Pay the deposit to confirm: call the outlet or pay at the counter.",
  Confirmed: "Confirmed. We'll be in touch before the day.",
  Delivered: "Delivered. Thank you! Any balance is due now.",
  Closed: "All done and paid. Thank you!",
  Cancelled: "This order was cancelled.",
};

/** The customer's private quote page. */
export default function CateringQuote() {
  const { t } = useShopT();
  const { code } = useParams<{ code: string }>();
  const [q, setQ] = useState<Quote | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => { shop<Quote>(`/catering/${code}`).then(setQ).catch(e => setError(e.message)); }, [code]);
  async function accept() {
    setBusy(true); setError(null);
    try { setQ(await shop<Quote>(`/catering/${code}/accept`, { method: "POST" })); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    setBusy(false);
  }
  if (!q) return error ? <p className="err">{error}</p> : <p className="muted">{t("Loading…")}</p>;
  const r = (n: number) => rupees(n, q.currency);
  const date = new Date(q.eventDate + "T00:00").toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long" });

  return (
    <>
      <h1>{t("Catering for {name}", { name: q.customerName })}</h1>
      <p className="muted">{date}{q.eventTime ? `, ${q.eventTime.slice(0, 5)}` : ""} · {t("{n} guests", { n: q.guests })} · {q.delivery ? t("delivered to {address}", { address: q.address ?? "" }) : t("collect from {outlet}", { outlet: q.outlet })}</p>
      <div className="card">
        <p style={{ margin: 0, fontWeight: 600 }}>{t(STEP[q.status] ?? q.status)}</p>
      </div>
      <h2>{q.status === "Requested" ? t("What you asked for (menu prices)") : t("Price")}</h2>
      <div className="card">
        {q.lines.map(l => <div key={l.menuItemId} className="sum-row"><span>{l.quantity} × {l.name}</span><span>{r(l.amount)}</span></div>)}
        {q.discountPercent > 0 && <div className="sum-row"><span>{t("Bulk discount {n}%", { n: q.discountPercent })}</span><span>{t("included")}</span></div>}
        {q.delivery && q.deliveryFee > 0 && <div className="sum-row"><span>{t("Delivery")}</span><span>{r(q.deliveryFee)}</span></div>}
        <div className="sum-row muted"><span>{t("Before {tax}", { tax: q.taxName })}</span><span>{r(q.subtotal)}</span></div>
        <div className="sum-row muted"><span>{q.taxName}</span><span>{r(q.tax)}</span></div>
        <div className="sum-row" style={{ fontWeight: 800, fontSize: 18 }}><span>{t("Total")}</span><span>{r(q.total)}</span></div>
        {q.status !== "Requested" && <>
          <div className="sum-row"><span>{t("Deposit to confirm")}</span><span>{r(q.depositDue)}</span></div>
          {q.paid > 0 && <div className="sum-row"><span>{t("Paid so far")}</span><span>{r(q.paid)}</span></div>}
        </>}
      </div>
      {error && <p className="err" role="alert">{error}</p>}
      {q.status === "Quoted" && <button className="go" style={{ width: "100%" }} onClick={accept} disabled={busy}><span>{busy ? "…" : t("Accept this price")}</span><span>{r(q.total)}</span></button>}
      {q.outletPhone && <p className="muted">Questions or changes? Call {q.outlet} on <a href={`tel:${q.outletPhone}`}>{q.outletPhone}</a>.</p>}
    </>
  );
}
