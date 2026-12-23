"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, Pill, Sheet, Toggle, useLoad } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { Choice, useSaving, type T } from "../front-desk/kit";
import { kindIcon, KINDS, lasts, PER, priceText, type Kind, type Online, type Per, type Service } from "./kit";

/** The hotel's list of trips, halls and services. A manager changes it, everyone can book from it. */
export function Offers({ url, services, cur, onSaved, onBook, toast }: { url: string; services: Service[]; cur: string; onSaved: (text: string) => void; onBook: (s: Service) => void; toast: T }) {
  const { manager } = useOutletScope();
  const [edit, setEdit] = useState<Service | "new" | null>(null);
  return (
    <section className="o-card">
      <div className="o-card-head"><div><h2>What we offer</h2><p>Prices include 13% VAT.</p></div>{manager && <button type="button" className="o-btn small" onClick={() => setEdit("new")}><Icon name="Plus" size={14} />Add a service</button>}</div>
      {services.length === 0 ? <Empty icon="CalendarCheck" title="Nothing here yet">{manager ? "For example a banquet hall by the hour, an airport pickup, a massage or a sunrise trip." : "Your manager adds the hotel's services here."}</Empty>
        : <div className="o-list">{services.map(s => (
          <button key={s.id} type="button" className="o-item hotel-row" onClick={() => manager ? setEdit(s) : s.active && onBook(s)} style={s.active ? undefined : { opacity: .6 }}>
            <span className="o-avatar"><Icon name={kindIcon(s.kind)} size={18} /></span>
            <div><b>{s.name}</b><small>{[KINDS.find(k => k[0] === s.kind)![1], s.per !== "Hour" && lasts(s.minutes), s.times.length > 0 && `at ${s.times.join(", ")}`, s.capacity && `up to ${s.capacity} people`, s.partner && `by ${s.partner}`].filter(Boolean).join(" · ")}</small></div>
            <div style={{ flex: "none", textAlign: "right" }}><b>{priceText(s, cur)}</b>{!s.active ? <Pill tone="mute">Not sold</Pill> : s.online && <Pill tone="info">Online</Pill>}</div>
          </button>))}</div>}
      {edit && <ServiceSheet url={url} s={edit === "new" ? null : edit} cur={cur} onClose={() => setEdit(null)} onSaved={() => { setEdit(null); onSaved("Service saved"); }} toast={toast} />}
    </section>
  );
}

const UNITS = [["1", "minutes"], ["60", "hours"], ["1440", "days"]] as const;

function ServiceSheet({ url, s, cur, onClose, onSaved, toast }: { url: string; s: Service | null; cur: string; onClose: () => void; onSaved: () => void; toast: T }) {
  const unit = !s ? "60" : s.minutes % 1440 === 0 ? "1440" : s.minutes % 60 === 0 ? "60" : "1";
  const [f, setF] = useState({ kind: s?.kind ?? "Event" as Kind, name: s?.name ?? "", description: s?.description ?? "", price: s ? String(s.price) : "", per: s?.per ?? "Hour" as Per, capacity: s?.capacity ? String(s.capacity) : "",
    exclusive: s?.exclusive ?? true, length: s ? String(s.minutes / Number(unit)) : "1", unit: unit as string, times: s?.times.join(", ") ?? "", noticeHours: String(s?.noticeHours ?? 24), online: s?.online ?? true, active: s?.active ?? true,
    byPartner: !!s?.partner, partner: s?.partner ?? "", licenceNo: s?.licenceNo ?? "" });
  const { busy, run } = useSaving(toast);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const licensed = f.kind === "Trip" || f.kind === "Trek";
  const pick = (kind: Kind) => set({ kind, ...(s ? {} : kind === "Event" ? { per: "Hour" as Per, exclusive: true } : { per: kind === "Transfer" ? "Booking" as Per : "Person" as Per, exclusive: false, ...(kind === "Trek" ? { unit: "1440", length: "5" } : {}) }) });
  const save = () => run(async () => {
    await call(`${url}/services${s ? `/${s.id}` : ""}`, { method: s ? "PUT" : "POST", body: JSON.stringify({ kind: f.kind, name: f.name, description: f.description || null, price: Number(f.price), per: f.per, capacity: Number(f.capacity) || null,
      exclusive: f.exclusive, minutes: Math.round(Number(f.length) * Number(f.unit)), times: f.times.split(/[,\s]+/).filter(Boolean).map(t => t.padStart(5, "0")), noticeHours: Number(f.noticeHours) || 0, online: f.online, active: f.active,
      partner: f.byPartner ? f.partner || null : null, licenceNo: f.licenceNo || null }) });
    onSaved();
  });
  return (
    <Sheet title={s ? s.name : "Add a service"} onClose={onClose} wide><div className="o-form">
      <div className="o-field">What is it?<Choice of={KINDS.map(([k, label]) => [k, label] as const)} value={f.kind} onChange={k => pick(k as Kind)} /></div>
      <label>Name<input value={f.name} maxLength={60} onChange={e => set({ name: e.target.value })} placeholder={{ Trip: "Nagarkot sunrise", Trek: "Langtang trek", Event: "Garden hall", Transfer: "Airport pickup", Wellness: "Full body massage", Other: "Laundry" }[f.kind]} /></label>
      {licensed && <>
        <p className="notice" style={{ margin: 0 }}>{f.kind === "Trek" ? "In Nepal only a licensed trekking agency may sell treks, and foreign guests need a licensed guide." : "In Nepal only a licensed travel agency may sell trips."} Hotels have no exception (Tourism Act 2035).</p>
        <div className="o-field">Who runs it?<Choice of={[["us", "We do, we have the licence"], ["them", "A licensed agency"]]} value={f.byPartner ? "them" : "us"} onChange={v => set({ byPartner: v === "them" })} /></div>
        <div className="row">{f.byPartner && <label>Agency&apos;s name<input value={f.partner} maxLength={80} onChange={e => set({ partner: e.target.value })} /></label>}
          <label>{f.byPartner ? "Their licence number" : "Your licence number"}<input value={f.licenceNo} maxLength={40} onChange={e => set({ licenceNo: e.target.value })} /></label></div>
        {f.byPartner && <span className="hint">The guest pays the agency, so it never goes on the hotel&apos;s bill. Guests see the agency&apos;s name and licence.</span>}</>}
      <div className="row"><label>Price ({cur}, VAT included)<input inputMode="decimal" value={f.price} onChange={e => set({ price: e.target.value })} placeholder="0 if it's free" /></label>
        <label>People at the same time<input type="number" inputMode="numeric" min={1} value={f.capacity} onChange={e => set({ capacity: e.target.value })} placeholder="No limit" /></label></div>
      <div className="o-field">The price is for<Choice of={(Object.keys(PER) as Per[]).map(p => [p, PER[p]] as const)} value={f.per} onChange={p => set({ per: p as Per })} /></div>
      {f.per !== "Hour" && <div className="row"><label>How long it takes<input type="number" inputMode="decimal" min={1} value={f.length} onChange={e => set({ length: e.target.value })} /></label>
        <label>In<select value={f.unit} onChange={e => set({ unit: e.target.value })}>{UNITS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></label></div>}
      <Toggle on={f.exclusive} label="One booking at a time" help="For a hall, a room or a single car." onChange={exclusive => set({ exclusive })} />
      <div className="row"><label>Start times (optional)<input value={f.times} maxLength={90} onChange={e => set({ times: e.target.value })} placeholder="06:00, 14:00" /></label>
        <label>Hours ahead guests must ask online<input type="number" inputMode="numeric" min={0} max={720} value={f.noticeHours} onChange={e => set({ noticeHours: e.target.value })} /></label></div>
      <label>About it (optional)<textarea rows={3} value={f.description} maxLength={600} onChange={e => set({ description: e.target.value })} placeholder="What's included, where to meet, what to bring" /></label>
      <Toggle on={f.online} label="Show it on the website" onChange={online => set({ online })} />
      {s && <Toggle on={f.active} label="Can be booked" help="A new price is for new bookings. Bookings already made keep theirs." onChange={active => set({ active })} />}
      <button type="button" className="o-btn primary big" disabled={busy || !f.name.trim() || f.price === "" || !(Number(f.price) >= 0) || (licensed && (!f.licenceNo.trim() || (f.byPartner && !f.partner.trim())))} onClick={save}>{busy ? "Saving…" : "Save"}</button>
    </div></Sheet>
  );
}

/** Switches online booking on, once everything an online seller must show is filled in. */
export function Website({ url, onSaved, toast }: { url: string; onSaved: (text: string) => void; toast: T }) {
  const online = useLoad<Online>(`${url}/online`);
  const [terms, setTerms] = useState<string | null>(null);
  const { busy, run } = useSaving(toast);
  const o = online.data;
  if (!o) return online.error ? <p className="err">{online.error}</p> : <Loading />;
  const text = terms ?? o.terms ?? "";
  const others = o.missing.filter(m => m !== "the cancellation terms");
  const save = (on: boolean) => run(async () => { online.setData(await call<Online>(`${url}/online`, { method: "PUT", body: JSON.stringify({ on, terms: text }) })); onSaved(on && !o.on ? "Guests can book online now" : !on && o.on ? "Online booking is off" : "Saved"); });
  return (
    <section className="o-card"><div className="o-card-head"><div><h2>Booking on your website</h2><p>Guests ask for a room, a trip, a hall or a service. You confirm or decline each one, and nothing is paid online.</p></div></div>
      <div className="o-form">
        <label>Your cancellation terms<textarea rows={4} value={text} maxLength={1000} onChange={e => setTerms(e.target.value)} placeholder="Free to cancel until two days before. After that we charge one night, or half the price of a trip or an event." /></label>
        <span className="hint">Nepal&apos;s E-Commerce Act 2081 wants online customers to see the business name, address, phone, PAN and these terms. The app shows them. Registering your business on the Commerce Department&apos;s e-commerce portal is something you do yourself.</span>
        {others.length > 0 && <p className="notice" style={{ margin: 0 }}>Head office still has to fill in {others.join(", ")} for this hotel, under Outlets.</p>}
        <Toggle on={o.on} disabled={busy || (!o.on && (others.length > 0 || !text.trim()))} label="Guests can book online" onChange={save} />
        <div className="o-head-actions"><button type="button" className="o-btn" disabled={busy || text === (o.terms ?? "") || (o.on && !text.trim())} onClick={() => save(o.on)}>Save the terms</button>
          {o.on && <a className="o-btn" href={o.link} target="_blank" rel="noreferrer"><Icon name="ExternalLink" size={16} />See the page</a>}</div>
      </div>
    </section>
  );
}
