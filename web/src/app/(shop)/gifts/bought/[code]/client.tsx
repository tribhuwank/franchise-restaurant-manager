"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { rupees, shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

type Bought = { code: string; outlet: string; countryCode: string; amount: number; currency: string; status: "AwaitingPayment" | "Paid" | "Failed";
  payment: { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null } | null;
  cardCode: string | null; recipientName: string | null; recipientPhone: string | null; message: string | null; texted: boolean };

/** After buying a gift card: pay, then see the card's code. The link is private to the buyer. */
export default function GiftBought() {
  const { t } = useShopT();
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

  if (!b) return error ? <><h1>{t("Not found")}</h1><p className="muted">{t("Check the link, or ask at any Nepali Grains.")}</p></> : <p className="muted">{t("Loading…")}</p>;
  return (
    <>
      <h1>{b.status === "Paid" ? t("Your gift card is ready") : b.status === "Failed" ? t("Payment didn't go through") : t("Pay for your gift card")}</h1>
      <div className="gift-card wallet-card">
        <span>{b.recipientName ? t("Nepali Grains gift card for {name}", { name: b.recipientName }) : t("Nepali Grains gift card")}</span>
        <b>{rupees(b.amount, b.currency)}</b>
        {b.cardCode && <span style={{ fontSize: 20, letterSpacing: 1.5, fontWeight: 700 }}>{b.cardCode}</span>}
        {b.message && <small>“{b.message}”</small>}
      </div>
      {b.status === "Paid" && <>
        <p>{b.recipientPhone && b.texted ? t("We've texted the code to {phone}, and to you.", { phone: b.recipientPhone }) : b.texted ? t("We've texted you the code too.") : t("Keep this code: it's what you show when you pay.")}</p>
        <p><Link className="chip on" href={`/gift/${b.cardCode}`}>{t("Check its balance")}</Link> <Link className="chip" href="/gifts">{t("Buy another")}</Link></p>
      </>}
      {waiting && b.payment && <div className="card rows" style={{ marginTop: 12 }}>
        {b.payment.qrImageUrl && <>
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img className="qr" src={b.payment.qrImageUrl} alt={t("QR code to pay {amount}", { amount: rupees(b.amount, b.currency) })} />
          <span className="muted">{t("Scan with your {app} app.", { app: b.payment.method })}</span>
        </>}
        {b.payment.checkoutUrl && <a className="go" href={b.payment.checkoutUrl}><span>{t("Open {app} to pay", { app: b.payment.method })}</span><span>{rupees(b.amount, b.currency)}</span></a>}
        {b.payment.error && <span className="err">{b.payment.error}</span>}
        <button className="chip" onClick={() => check(true)}>{t("I've paid, check now")}</button>
      </div>}
      {b.status === "Failed" && <p><span className="err">{b.payment?.error ?? t("Nothing was charged.")}</span> <Link className="chip" href="/gifts">{t("Try again")}</Link></p>}
      {error && <p className="err">{error}</p>}
    </>
  );
}
