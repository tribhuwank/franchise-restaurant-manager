"use client";
import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { remembered, shop } from "@/lib/shop";

type Slot = { at: string; label: string; free: boolean };
type SlotDay = { outlet: string; date: string; open: boolean; closed: string | null; maxParty: number; phone: string | null; slots: Slot[] };
type Booked = { code: string };

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

/** Pick a day, party size and time, then leave a name and number. */
export default function BookPage() {
  const { outletId } = useParams<{ outletId: string }>();
  const router = useRouter();
  const days = Array.from({ length: 14 }, (_, i) => { const d = new Date(); d.setDate(d.getDate() + i); return d; });
  const [date, setDate] = useState(iso(days[0]));
  const [size, setSize] = useState(2);
  const [day, setDay] = useState<SlotDay | null>(null);
  const [at, setAt] = useState<string | null>(null);
  const [name, setName] = useState(() => remembered.get("name", ""));
  const [phone, setPhone] = useState(() => remembered.get("phone", ""));
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    shop<SlotDay>(`/outlets/${outletId}/booking-slots?date=${date}&size=${size}`).then(d => { setDay(d); setError(null); }).catch(e => setError(e.message));
  }, [outletId, date, size]);
  useEffect(load, [load]);

  async function book() {
    if (!at) return;
    setBusy(true); setError(null);
    try {
      const b = await shop<Booked>(`/outlets/${outletId}/bookings`, { method: "POST", body: { name, phone, partySize: size, at, note: note.trim() || null } });
      remembered.set("name", name); remembered.set("phone", phone);
      router.push(`/booking/${b.code}`);
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); setBusy(false); load(); }
  }

  const max = day?.maxParty ?? 10;
  return (
    <>
      <Link href="/book" className="chip">← All restaurants</Link>
      <h1>Book at {day?.outlet ?? "…"}</h1>
      <h2>How many people?</h2>
      <div className="chips">
        {Array.from({ length: max }, (_, i) => i + 1).map(n => (
          <button key={n} className={`chip ${n === size ? "on" : ""}`} aria-pressed={n === size} onClick={() => { setSize(n); setAt(null); }}>{n}</button>
        ))}
      </div>
      <p className="muted">More than {max}? Please call us{day?.phone ? ` on ${day.phone}` : ""}.</p>
      <h2>Which day?</h2>
      <div className="chips">
        {days.map((d, i) => (
          <button key={iso(d)} className={`chip ${iso(d) === date ? "on" : ""}`} aria-pressed={iso(d) === date} onClick={() => { setDate(iso(d)); setAt(null); }}>
            {i === 0 ? "Today" : i === 1 ? "Tomorrow" : d.toLocaleDateString([], { weekday: "short", day: "numeric", month: "short" })}
          </button>
        ))}
      </div>
      <h2>What time?</h2>
      {day && !day.open && <p className="card err">{day.closed}</p>}
      {day?.open && day.slots.length === 0 && <p className="muted">No more times today. Try another day.</p>}
      {day?.open && day.slots.length > 0 && !day.slots.some(s => s.free) && <p className="muted">We&apos;re full for {size} that day. Try another day or a smaller table.</p>}
      <div className="slots">
        {day?.slots.map(s => (
          <button key={s.at} disabled={!s.free} className={`chip ${s.at === at ? "on" : ""}`} aria-pressed={s.at === at} onClick={() => setAt(s.at)}>{s.label}</button>
        ))}
      </div>
      {at && (
        <div className="card" style={{ marginTop: 16 }}>
          <label className="field">Your name<input value={name} onChange={e => setName(e.target.value)} autoComplete="name" maxLength={80} /></label>
          <label className="field">Mobile number<input value={phone} onChange={e => setPhone(e.target.value)} inputMode="tel" autoComplete="tel" placeholder="98XXXXXXXX" /></label>
          <label className="field">Anything we should know? <span className="muted" style={{ fontWeight: 400 }}>(optional)</span>
            <textarea value={note} onChange={e => setNote(e.target.value)} maxLength={300} placeholder="Birthday, high chair, window seat…" /></label>
          {error && <p className="err" role="alert">{error}</p>}
          <button className="go" style={{ width: "100%" }} disabled={busy || !name.trim() || !phone.trim()} onClick={book}>
            <span>{busy ? "Booking…" : `Book for ${size}`}</span><span>{day?.slots.find(s => s.at === at)?.label}</span>
          </button>
          <p className="muted">We&apos;ll text a confirmation and a reminder two hours before.</p>
        </div>
      )}
      {!at && error && <p className="err" role="alert">{error}</p>}
    </>
  );
}
