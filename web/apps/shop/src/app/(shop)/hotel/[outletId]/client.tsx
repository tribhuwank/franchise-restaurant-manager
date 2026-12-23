"use client";
import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { remembered, rupees, shop, type ShopHotelPage, type ShopHotelRoom, type ShopHotelService } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

const addDays = (d: string, n: number) => new Date(Date.parse(`${d}T00:00:00Z`) + n * 86_400_000).toISOString().slice(0, 10);
const nightsBetween = (a: string, b: string) => Math.round((Date.parse(b) - Date.parse(a)) / 86_400_000);
type Pick = { room: ShopHotelRoom; service?: undefined } | { service: ShopHotelService; room?: undefined };

/** One hotel: its rooms for the nights you pick, its trips, halls and services, and who you are buying from. */
export default function HotelPage() {
  const { t } = useShopT();
  const { outletId } = useParams<{ outletId: string }>();
  const [hotel, setHotel] = useState<ShopHotelPage | null>(null);
  const [nights, setNights] = useState<{ from: string; to: string } | null>(null);
  const [picked, setPicked] = useState<Pick | null>(null);
  const [error, setError] = useState<string | null>(null);
  const query = nights && nights.to > nights.from ? `?from=${nights.from}&to=${nights.to}` : "";
  useEffect(() => {
    let live = true;
    shop<ShopHotelPage>(`/hotels/${outletId}${query}`).then(h => { if (live) { setHotel(h); setError(null); } }).catch(e => { if (live) setError(e.message); });
    return () => { live = false; };
  }, [outletId, query]);
  const [stay, setStay] = useState({ people: "2", children: "0" });

  if (!hotel) return error ? <><h1>{t("Hotel not found")}</h1><p className="muted">{t("It may not take online bookings now.")} <Link href="/hotel">{t("See our hotels")}</Link></p></> : <p className="muted">{t("Loading…")}</p>;
  const { from, to } = nights ?? { from: addDays(hotel.today, 1), to: addDays(hotel.today, 2) };
  const count = nightsBetween(from, to), guests = Number(stay.people) + Number(stay.children);
  const per = (s: ShopHotelService) => s.price === 0 ? t("Free") : s.per === "Person" ? t("{price} a person", { price: rupees(s.price, hotel.currency) }) : s.per === "Hour" ? t("{price} an hour", { price: rupees(s.price, hotel.currency) }) : rupees(s.price, hotel.currency);
  const lasts = (m: number) => m === 1440 ? t("1 day") : m % 1440 === 0 ? t("{n} days", { n: m / 1440 }) : m === 60 ? t("1 hour") : m % 60 === 0 ? t("{n} hours", { n: m / 60 }) : t("{n} minutes", { n: m });

  if (picked) return <Ask hotel={hotel} picked={picked} from={from} to={to} people={stay.people} childrenCount={stay.children} onBack={() => setPicked(null)} />;
  return (
    <>
      <Link href="/hotel" className="chip">{t("← All hotels")}</Link>
      <h1>{hotel.name}</h1>
      <p className="muted">{hotel.address} · <a href={`tel:${hotel.phone}`}>{hotel.phone}</a></p>
      {error && <p className="err" role="alert">{error}</p>}
      {hotel.rooms.length > 0 && <section>
        <h2>{t("Rooms")}</h2>
        <div className="card">
          <div className="two">
            <label className="field">{t("Arrive")}<input type="date" value={from} min={hotel.today} onChange={e => { const a = e.target.value; if (a) setNights({ from: a, to: to > a ? to : addDays(a, 1) }); }} /></label>
            <label className="field">{t("Leave")}<input type="date" value={to} min={addDays(from, 1)} onChange={e => e.target.value && setNights({ from, to: e.target.value })} /></label>
            <label className="field">{t("Adults")}<input type="number" inputMode="numeric" min={1} max={20} value={stay.people} onChange={e => setStay({ ...stay, people: e.target.value })} /></label>
            <label className="field">{t("Under 18")}<input type="number" inputMode="numeric" min={0} max={20} value={stay.children} onChange={e => setStay({ ...stay, children: e.target.value })} /></label>
          </div>
          {!nights && <button type="button" className="go" style={{ width: "100%" }} onClick={() => setNights({ from, to })}><span>{t("See what's free")}</span></button>}
        </div>
        <div className="items" style={{ marginTop: 14 }}>{hotel.rooms.map(r => (
          <div key={r.id} className="card item"><span><b>{r.name}</b><span className="muted">{t("{price} a night", { price: rupees(r.rate, hotel.currency) })} · {t("sleeps {n}", { n: r.sleeps })}</span>{r.note && <><br /><span className="muted">{r.note}</span></>}
            {guests > r.sleeps && <><br /><span className="muted">{t("Too small for {n} people", { n: guests })}</span></>}</span>
            {nights && (r.free ? <button type="button" className="add" disabled={guests > r.sleeps || count < 1} onClick={() => setPicked({ room: r })}>{t("Book")}</button> : <span className="tag off">{t("Full")}</span>)}</div>))}</div>
      </section>}
      {hotel.services.length > 0 && <section>
        <h2>{t("Trips, events and services")}</h2>
        <div className="items">{hotel.services.map(s => (
          <div key={s.id} className="card item"><span><b>{s.name}</b><span className="muted">{per(s)}{s.per !== "Hour" ? ` · ${lasts(s.minutes)}` : ""}{s.capacity ? ` · ${t("up to {n} people", { n: s.capacity })}` : ""}</span>
            {s.description && <><br />{s.description}</>}{s.licenceNo && <><br /><span className="muted">{s.partner ? t("Run by {name}, licence {no}", { name: s.partner, no: s.licenceNo }) : t("Licence {no}", { no: s.licenceNo })}</span></>}</span>
            <button type="button" className="add" onClick={() => setPicked({ service: s })}>{t("Book")}</button></div>))}</div>
      </section>}
      <h2>{t("Good to know")}</h2>
      <div className="card rows">
        <span>{t("Check-in from {in}, check-out by {out}.", { in: hotel.checkIn, out: hotel.checkOut })} {t("Every guest shows an identity document; visitors from abroad show their passport and visa.")}</span>
        <span>{t("Prices include VAT.")}</span>
        <strong>{t("If you cancel")}</strong><span style={{ whiteSpace: "pre-line" }}>{hotel.terms}</span>
        <strong>{t("You are buying from")}</strong><span>{hotel.legalName}, {hotel.address}<br />{hotel.taxLabel}: {hotel.taxNumber}<br />{t("Questions and complaints: {phone}", { phone: hotel.phone })}</span>
      </div>
    </>
  );
}

/** The last step: when, who, and the terms. It sends a request; the hotel answers. */
function Ask({ hotel, picked, from, to, people: adults, childrenCount, onBack }: { hotel: ShopHotelPage; picked: Pick; from: string; to: string; people: string; childrenCount: string; onBack: () => void }) {
  const { t } = useShopT();
  const router = useRouter();
  const s = picked.service, r = picked.room;
  const [f, setF] = useState(() => ({ date: addDays(hotel.today, 1 + Math.floor((s?.noticeHours ?? 0) / 24)), time: s?.times[0] ?? "10:00", people: s ? "1" : adults, hours: "2", name: remembered.get("name", ""), phone: remembered.get("phone", ""), email: "", note: "" }));
  const [accept, setAccept] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setF({ ...f, [k]: e.target.value });
  const nights = nightsBetween(from, to);
  const total = r ? r.rate * nights : s!.price * (s!.per === "Person" ? Number(f.people) : s!.per === "Hour" ? Number(f.hours) : 1);

  async function send() {
    setBusy(true); setError(null);
    try {
      const b = await shop<{ code: string }>(`/hotels/${hotel.id}/bookings`, { method: "POST", body: { name: f.name, phone: f.phone, email: f.email.trim() || null, note: f.note.trim() || null, acceptTerms: accept,
        ...(r ? { typeId: r.id, arrive: from, depart: to, people: Number(adults), children: Number(childrenCount) } : { serviceId: s!.id, date: f.date, time: f.time, people: Number(f.people), hours: s!.per === "Hour" ? Number(f.hours) : null }) } });
      remembered.set("name", f.name); remembered.set("phone", f.phone);
      router.push(`/hotel/booking/${b.code}`);
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); setBusy(false); }
  }

  return (
    <>
      <button type="button" className="chip" onClick={onBack}>← {hotel.name}</button>
      <h1>{r?.name ?? s!.name}</h1>
      {r ? <p className="muted">{nights === 1 ? t("{from} to {to}, 1 night", { from, to }) : t("{from} to {to}, {n} nights", { from, to, n: nights })}</p> : s!.description && <p className="muted">{s!.description}</p>}
      <div className="card">
        {s && <>
          <div className="two">
            <label className="field">{t("Date")}<input type="date" min={hotel.today} value={f.date} onChange={set("date")} /></label>
            {s.times.length === 0 && <label className="field">{t("Time")}<input type="time" value={f.time} onChange={set("time")} /></label>}
            <label className="field">{t("People")}<input type="number" inputMode="numeric" min={1} max={s.capacity ?? undefined} value={f.people} onChange={set("people")} /></label>
            {s.per === "Hour" && <label className="field">{t("Hours")}<input type="number" inputMode="numeric" min={1} max={72} value={f.hours} onChange={set("hours")} /></label>}
          </div>
          {s.times.length > 0 && <div className="chips">{s.times.map(x => <button key={x} type="button" className={`chip ${x === f.time ? "on" : ""}`} aria-pressed={x === f.time} onClick={() => setF({ ...f, time: x })}>{x}</button>)}</div>}
          {s.kind === "Trek" && <p className="muted">{t("Visitors from abroad need a licensed guide and a trekking permit. The agency arranges both.")}</p>}
        </>}
        <label className="field">{t("Your name")}<input value={f.name} onChange={set("name")} autoComplete="name" maxLength={80} /></label>
        <label className="field">{t("Phone number")}<input value={f.phone} onChange={set("phone")} inputMode="tel" autoComplete="tel" maxLength={20} placeholder="98XXXXXXXX, +44…" /></label>
        <label className="field">{t("Email (optional)")}<input type="email" value={f.email} onChange={set("email")} autoComplete="email" maxLength={120} /></label>
        <label className="field">{t("Anything we should know?")} <span className="muted" style={{ fontWeight: 400 }}>{t("(optional)")}</span><textarea value={f.note} onChange={set("note")} maxLength={300} /></label>
        <h3 style={{ marginBottom: 4 }}>{t("If you cancel")}</h3>
        <p className="muted" style={{ whiteSpace: "pre-line", marginTop: 0 }}>{hotel.terms}</p>
        <label className={`radio ${accept ? "on" : ""}`}><input type="checkbox" checked={accept} onChange={e => setAccept(e.target.checked)} style={{ width: 22, height: 22, minHeight: 0, flex: "none" }} />{t("I accept these terms")}</label>
        {error && <p className="err" role="alert">{error}</p>}
        <button type="button" className="go" style={{ width: "100%" }} disabled={busy || !accept || !f.name.trim() || !f.phone.trim() || !(total >= 0)} onClick={send}>
          <span>{busy ? t("Sending…") : t("Send the request")}</span><span>{total > 0 ? rupees(total, hotel.currency) : t("Free")}</span></button>
        <p className="muted">{s?.partner ? t("You pay {name}, who runs it. Nothing is charged now.", { name: s.partner }) : t("You pay at the hotel. Nothing is charged now, and it's booked once the hotel confirms.")}</p>
      </div>
    </>
  );
}
