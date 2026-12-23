"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { rupees, shop } from "@/lib/shop";
import { dateLocale, useShopT } from "@/lib/shop-i18n";

type HotelBooking = { code: string; status: string; hotel: string; hotelPhone: string | null; address: string | null; what: string; kind: string | null; date: string; time: string | null; depart: string | null; name: string; people: number;
  children: number; hours: number | null; amount: number; currency: string; reason: string | null; canCancel: boolean; partner: string | null; licenceNo: string | null; terms: string | null; checkIn: string | null };

const HOTEL_STATUS: Record<string, string> = { Requested: "We've sent your request", Confirmed: "It's booked", Done: "Thank you for coming", Declined: "Sorry, this can't be booked", Cancelled: "Booking cancelled", NoShow: "We missed you" };

/** The guest's private page: whether the hotel confirmed, and the details. */
export default function HotelBookingPage() {
  const { t, lang } = useShopT();
  const { code } = useParams<{ code: string }>();
  const [b, setB] = useState<HotelBooking | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const waiting = b === null || b.status === "Requested";
  useEffect(() => {
    let live = true;
    const load = () => shop<HotelBooking>(`/hotel-bookings/${code}`).then(x => { if (live) setB(x); }).catch(e => { if (live) setError(e.message); });
    load();
    const timer = waiting ? setInterval(load, 30_000) : undefined;
    return () => { live = false; clearInterval(timer); };
  }, [code, waiting]);

  async function cancel() {
    if (!window.confirm(t("Cancel this booking?"))) return;
    setBusy(true); setError(null);
    try { setB(await shop<HotelBooking>(`/hotel-bookings/${code}/cancel`, { method: "POST" })); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    setBusy(false);
  }

  if (!b) return error ? <><h1>{t("Booking not found")}</h1><p className="muted"><Link href="/hotel">{t("See our hotels")}</Link></p></> : <p className="muted">{t("Loading…")}</p>;
  const day = (d: string) => new Date(`${d}T00:00:00Z`).toLocaleDateString(dateLocale(lang), { timeZone: "UTC", weekday: "short", day: "numeric", month: "short", year: "numeric" });
  return (
    <>
      <h1>{t(HOTEL_STATUS[b.status] ?? b.status)}</h1>
      {b.status === "Requested" && <p className="muted">{t("The hotel will confirm it or call you. Keep this page: it shows the answer.")}</p>}
      {b.reason && <p className="card">{b.reason}</p>}
      <div className="card rows">
        <span className="big">{b.what}</span>
        <span>{b.depart ? t("{from} to {to}", { from: day(b.date), to: day(b.depart) }) : `${day(b.date)}, ${b.time}`}{b.checkIn ? ` · ${t("check-in from {time}", { time: b.checkIn })}` : ""}</span>
        <span>{b.people + b.children === 1 ? t("1 person, under {name}", { name: b.name }) : t("{n} people, under {name}", { n: b.people + b.children, name: b.name })}{b.hours ? ` · ${b.hours === 1 ? t("1 hour") : t("{n} hours", { n: b.hours })}` : ""}</span>
        <strong>{b.amount > 0 ? rupees(b.amount, b.currency) : t("Free")}</strong>
        {b.partner && <span className="muted">{t("Run by {name}, licence {no}", { name: b.partner, no: b.licenceNo ?? "" })}</span>}
        <span className="muted">{b.hotel}{b.address ? `, ${b.address}` : ""}</span>
        {b.hotelPhone && <a href={`tel:${b.hotelPhone}`}>📞 {b.hotelPhone}</a>}
      </div>
      {b.terms && (b.status === "Requested" || b.status === "Confirmed") && <div className="card rows"><strong>{t("If you cancel")}</strong><span style={{ whiteSpace: "pre-line" }}>{b.terms}</span></div>}
      {error && <p className="err" role="alert">{error}</p>}
      {b.canCancel ? <button type="button" className="chip" disabled={busy} onClick={cancel} style={{ marginTop: 12 }}>{busy ? t("Cancelling…") : t("Cancel booking")}</button>
        : b.status === "Confirmed" && <p className="muted">{t("To change or cancel it, call the hotel.")}</p>}
    </>
  );
}
