"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { shop } from "@/lib/shop";

type GuestBooking = { code: string; outlet: string; outletPhone: string | null; address: string | null; name: string; partySize: number; at: string; when: string; status: string; canCancel: boolean };

const STATUS: Record<string, string> = { Booked: "You're booked", Seated: "Enjoy your meal", Cancelled: "Booking cancelled", NoShow: "We missed you" };

/** The guest's link from the confirmation text: see the booking or cancel it. */
export default function BookingPage() {
  const { code } = useParams<{ code: string }>();
  const [b, setB] = useState<GuestBooking | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => { shop<GuestBooking>(`/bookings/${code}`).then(setB).catch(e => setError(e.message)); }, [code]);

  async function cancel() {
    if (!window.confirm("Cancel this booking?")) return;
    setBusy(true);
    try { setB(await shop<GuestBooking>(`/bookings/${code}/cancel`, { method: "POST" })); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    setBusy(false);
  }

  if (!b) return error ? <><h1>Booking not found</h1><p className="muted">Check the link in your text, or <Link href="/book">make a new booking</Link>.</p></> : <p className="muted">Loading…</p>;
  return (
    <>
      <h1>{STATUS[b.status] ?? b.status}</h1>
      <div className="card rows">
        <span className="big">{b.when}</span>
        <span>Table for {b.partySize}, under {b.name}</span>
        <span className="muted">Nepali Grains {b.outlet}{b.address ? `, ${b.address}` : ""}</span>
        {b.outletPhone && <a href={`tel:${b.outletPhone}`}>📞 {b.outletPhone}</a>}
      </div>
      {b.status === "Booked" && <p className="muted">We&apos;ll text you a reminder two hours before. We hold the table for 15 minutes after your time.</p>}
      {error && <p className="err" role="alert">{error}</p>}
      {b.canCancel && <button className="chip" disabled={busy} onClick={cancel} style={{ marginTop: 12 }}>{busy ? "Cancelling…" : "Cancel booking"}</button>}
      {b.status !== "Booked" && <p><Link href="/book" className="chip">Book again</Link></p>}
    </>
  );
}
