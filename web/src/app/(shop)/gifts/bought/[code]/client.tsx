"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { rupees, shop } from "@/lib/shop";

type Bought = { code: string; outlet: string; countryCode: string; amount: number; currency: string; status: "AwaitingPayment" | "Paid" | "Failed";
  payment: { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null } | null;
  cardCode: string | null; recipientName: string | null; recipientPhone: string | null; message: string | null; texted: boolean };

/** After buying a gift card: pay, then see the card's code. The link is private to the buyer. */
export default function GiftBought() {
  const { code } = useParams<{ code: string }>();
  const [b, setB] = useState<Bought | null>(null);
  const [error, setError] = useState<string | null>(null);
  const check = useCallback((post: boolean) => shop<Bought>(`/gift-cards/bought/${code}${post ? "/check" : ""}`, post ? { method: "POST" } : undefined)
    .then(x => { setB(x); setError(null); }).catch(e => setError(e.message)), [code]);
  const waiting = b?.status === "AwaitingPayment";
  useEffect(() => { const first = setTimeout(() => check(false), 0); return () => clearTimeout(first); }, [check]);
  // While the payment is open, ask the provider every few seconds.
  useEffect(() => {
    if (!waiting) return;
    const id = setInterval(() => check(true), 5000);
    return () => clearInterval(id);
  }, [check, waiting]);

  if (!b) return error ? <><h1>Not found</h1><p className="muted">Check the link, or ask at any Nepali Grains.</p></> : <p className="muted">Loading…</p>;
  return (
    <>
      <h1>{b.status === "Paid" ? "Your gift card is ready" : b.status === "Failed" ? "Payment didn't go through" : "Pay for your gift card"}</h1>
      <div className="gift-card wallet-card">
        <span>Nepali Grains gift card{b.recipientName ? ` for ${b.recipientName}` : ""}</span>
        <b>{rupees(b.amount, b.currency)}</b>
        {b.cardCode && <span style={{ fontSize: 20, letterSpacing: 1.5, fontWeight: 700 }}>{b.cardCode}</span>}
        {b.message && <small>“{b.message}”</small>}
      </div>
      {b.status === "Paid" && <>
        <p>{b.recipientPhone && b.texted ? `We've texted the code to ${b.recipientPhone}, and to you.` : b.texted ? "We've texted you the code too." : "Keep this code: it's what you show when you pay."}</p>
        <p><Link className="chip on" href={`/gift/${b.cardCode}`}>Check its balance</Link> <Link className="chip" href="/gifts">Buy another</Link></p>
      </>}
      {waiting && b.payment && <div className="card rows" style={{ marginTop: 12 }}>
        {b.payment.qrImageUrl && <>
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img className="qr" src={b.payment.qrImageUrl} alt={`QR code to pay ${rupees(b.amount, b.currency)}`} />
          <span className="muted">Scan with your {b.payment.method} app.</span>
        </>}
        {b.payment.checkoutUrl && <a className="go" href={b.payment.checkoutUrl}><span>Open {b.payment.method} to pay</span><span>{rupees(b.amount, b.currency)}</span></a>}
        {b.payment.error && <span className="err">{b.payment.error}</span>}
        <button className="chip" onClick={() => check(true)}>I&apos;ve paid, check now</button>
      </div>}
      {b.status === "Failed" && <p><span className="err">{b.payment?.error ?? "Nothing was charged."}</span> <Link className="chip" href="/gifts">Try again</Link></p>}
      {error && <p className="err">{error}</p>}
    </>
  );
}
