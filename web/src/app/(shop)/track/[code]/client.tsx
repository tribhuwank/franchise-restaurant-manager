"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { rupees, shop, type Track } from "@/lib/shop";

const DELIVERY_STEPS = ["Order received", "Cooking", "Packed, waiting for the rider", "On the way", "Delivered"];
const PICKUP_STEPS = ["Order received", "Cooking", "Ready to collect", "Collected"];

/** Where the order has got to. 0 is received; the last step means finished. */
function stepOf(t: Track): number {
  if (t.delivery?.status === "Delivered") return 4;
  if (t.delivery?.status === "OnTheWay") return 3;
  switch (t.status) {
    case "New": case "Preparing": return 1;
    case "Ready": return 2;
    case "Served": return t.type === "Pickup" ? 3 : 2;
    default: return 0;
  }
}

const time = (d: Date) => d.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });

/** The customer's tracking page: the link they keep after ordering. */
export default function TrackPage() {
  const { code } = useParams<{ code: string }>();
  const [t, setT] = useState<Track | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let stop = false;
    let current: Track | null = null;
    const load = async () => {
      try {
        // While a wallet payment is open, ask the provider too, in case the customer paid but didn't come back here.
        const pending = current?.payment?.status === "Pending";
        const next = await shop<Track>(`/track/${code}${pending ? "/check" : ""}`, pending ? { method: "POST" } : undefined);
        if (!stop) { current = next; setT(next); setError(null); }
      } catch (e) { if (!stop) setError(e instanceof Error ? e.message : String(e)); }
    };
    load();
    const id = setInterval(load, 10_000);
    return () => { stop = true; clearInterval(id); };
  }, [code]);

  if (!t) return error ? <><h1>Order not found</h1><p className="muted">Check the link, or <Link href="/order">start a new order</Link>.</p></> : <p className="muted">Loading your order…</p>;

  const money = (n: number) => rupees(n, t.currency);
  const steps = t.type === "Delivery" ? DELIVERY_STEPS : PICKUP_STEPS;
  const now = stepOf(t);
  const done = now === steps.length - 1;
  const cancelled = t.status === "Cancelled";
  const failed = t.delivery?.status === "Failed";
  const waitingPay = t.status === "AwaitingPayment";
  const due = t.delivery ? new Date(Date.parse(t.createdAt) + t.delivery.promisedMinutes * 60_000) : null;

  return (
    <>
      <p className="muted">Order #{t.number} · {t.outletName}, {t.outletCity}</p>
      <h1>{cancelled ? "This order was cancelled" : failed ? "We couldn't deliver this order" : waitingPay ? "Waiting for your payment"
        : done ? (t.type === "Delivery" ? "Delivered. Enjoy your meal!" : "Collected. Enjoy your meal!") : `Thanks${t.name ? `, ${t.name}` : ""}! ${steps[now]}`}</h1>
      {!cancelled && !failed && !waitingPay && !done && due && <p className="big">Expected by {time(due)}</p>}
      {failed && <p>The restaurant will call you. If you paid online, the money will be returned.</p>}

      {waitingPay && t.payment && (
        <div className="card">
          {t.payment.status === "Failed"
            ? <p className="err">{t.payment.error ?? "The payment didn't go through."} Nothing was charged. Please order again and choose another way to pay.</p>
            : <>
              <p>Your order goes to the kitchen as soon as {t.payment.method} confirms the payment of <b>{money(t.total)}</b>.</p>
              {t.payment.checkoutUrl && <a className="go" href={t.payment.checkoutUrl}><span>Pay with {t.payment.method}</span><span>{money(t.total)}</span></a>}
              {/* eslint-disable-next-line @next/next/no-img-element */}
              {t.payment.qrImageUrl && <><img className="qr" src={t.payment.qrImageUrl} alt={`${t.payment.method} QR code`} /><p className="muted" style={{ textAlign: "center" }}>Scan with any UPI app, or save it and open it from your UPI app.</p></>}
              <p className="muted">This page updates by itself once you&apos;ve paid.</p>
            </>}
        </div>
      )}

      {!cancelled && !waitingPay && (
        <ol className="steps" aria-label="Order progress">
          {steps.map((s, i) => <li key={s} className={i < now || done ? "done" : i === now ? "now" : ""} aria-current={i === now ? "step" : undefined}>{s}</li>)}
        </ol>
      )}

      {t.delivery && (
        <div className="card rows">
          <b>Delivering to</b><span>{t.delivery.address}</span>
          {t.delivery.riderName && <span className="muted">Your rider: {t.delivery.riderName}</span>}
        </div>
      )}

      <h2>Your order</h2>
      <div className="card rows">
        {t.lines.map(l => <div key={l.menuItemId} className="row"><span>{l.quantity} × {l.name}</span><span>{money(l.unitPrice * l.quantity)}</span></div>)}
        {t.deliveryFee > 0 && <div className="row"><span>Delivery charge</span><span>{money(t.deliveryFee)}</span></div>}
        <div className="row total"><span>{t.paymentMethod === "Cash" ? (t.type === "Delivery" ? "Pay the rider" : "Pay at the counter") : "Total"}</span><span>{money(t.total)}</span></div>
        <span className="muted">{t.paymentMethod === "Cash" ? "Cash" : t.paymentMethod}{t.payment?.status === "Paid" && t.paymentMethod !== "Cash" ? " · paid" : ""}</span>
      </div>
      <p className="muted">Keep this page to follow your order. <Link href={`/order/${t.outletId}`}>Order again</Link></p>
    </>
  );
}
