"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { money, Sheet, useLoad } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { Choice, count, day, useSaving, type StayRow, type T } from "../front-desk/kit";
import { BookingPill, lasts, priceText, quantity, type Diary, type Row, type Service } from "./kit";

/** Which open bill a service goes on: a guest's room, or a bill of its own. */
function BillPicker({ url, value, onChange, phone }: { url: string; value: number | null; onChange: (id: number | null) => void; phone?: string | null }) {
  const open = useLoad<StayRow[]>(`${url}/stays?open=true`);
  const digits = (p: string | null | undefined) => (p ?? "").replace(/\D/g, "").slice(-10);
  // The guest who asked is probably the one with the same phone number.
  const list = (open.data ?? []).toSorted((a, b) => Number(digits(b.phone) === digits(phone) && !!phone) - Number(digits(a.phone) === digits(phone) && !!phone) || Number(b.status === "InHouse") - Number(a.status === "InHouse"));
  return (
    <label>Put it on<select value={value ?? ""} onChange={e => onChange(Number(e.target.value) || null)}>
      <option value="">A bill of its own</option>
      {list.map(s => <option key={s.id} value={s.id}>{s.visit ? `${s.guestName}'s open bill` : s.roomName ? `Room ${s.roomName}, ${s.guestName}` : `${s.guestName}, arrives ${day(s.arrive)}`}</option>)}
    </select></label>
  );
}

/** A new booking of a service, or a change to one. */
export function BookServiceSheet({ url, d, start, change, onClose, onDone, toast }: { url: string; d: Diary; start?: Service; change?: Row; onClose: () => void; onDone: (r: Row) => void; toast: T }) {
  const { manager } = useOutletScope();
  const services = d.services.filter(s => s.active || s.id === change?.serviceId);
  const first = services.find(s => s.id === (change?.serviceId ?? start?.id)) ?? (services.length === 1 ? services[0] : undefined);
  const [f, setF] = useState({ serviceId: first?.id ?? 0, date: change?.date ?? d.today, time: change?.time ?? first?.times[0] ?? "10:00", people: String(change?.people ?? 1), hours: String(change?.hours ?? 1),
    name: change?.name ?? "", phone: change?.phone ?? "", email: change?.email ?? "", note: change?.note ?? "", price: change ? String(change.unitPrice) : "" });
  const [stay, setStay] = useState<number | null>(null);
  const { busy, run } = useSaving(toast);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const s = services.find(x => x.id === f.serviceId);
  const unit = f.price === "" ? s?.price ?? 0 : Number(f.price);
  const total = s ? unit * quantity(s.per, Number(f.people), Number(f.hours)) : 0;
  const save = () => run(async () => onDone(await call<Row>(`${url}/bookings${change ? `/${change.id}` : ""}`, { method: change ? "PUT" : "POST", body: JSON.stringify({ ...f, people: Number(f.people), hours: s?.per === "Hour" ? Number(f.hours) : null,
    phone: f.phone || null, email: f.email || null, note: f.note || null, price: f.price === "" ? null : Number(f.price), stayId: stay }) })));
  return (
    <Sheet title={change ? "Change the booking" : "New booking"} onClose={onClose} wide>
      <div className="o-form">
        {!change && <div className="o-field">What<div className="o-choice pay-khata">{services.map(x => (
          <button key={x.id} type="button" aria-pressed={x.id === f.serviceId} onClick={() => set({ serviceId: x.id, price: "", time: x.times[0] ?? f.time })}><b>{x.name}</b><small>{priceText(x, d.currency)}{x.partner ? `, by ${x.partner}` : ""}</small></button>))}</div></div>}
        {s && <>
          <div className="row">
            <label>Day<input type="date" value={f.date} min={change ? undefined : d.today} onChange={e => set({ date: e.target.value })} /></label>
            <label>Starts at<input type="time" value={f.time} onChange={e => set({ time: e.target.value })} /></label>
            {s.per === "Hour" && <label>Hours<input type="number" inputMode="numeric" min={1} max={72} value={f.hours} onChange={e => set({ hours: e.target.value })} /></label>}
            <label>People<input type="number" inputMode="numeric" min={1} max={s.capacity ?? 5000} value={f.people} onChange={e => set({ people: e.target.value })} /></label>
          </div>
          {s.times.length > 0 && <div className="o-field">Usual times<Choice of={s.times.map(t => [t, t] as const)} value={f.time} onChange={time => set({ time })} /></div>}
          <span className="hint">{[s.per !== "Hour" && `Takes ${lasts(s.minutes)}`, s.capacity && `up to ${s.capacity} people`, s.exclusive && "one booking at a time"].filter(Boolean).join(", ")}</span>
          <div className="row"><label>Guest&apos;s name<input value={f.name} maxLength={80} onChange={e => set({ name: e.target.value })} /></label><label>Phone<input inputMode="tel" value={f.phone} maxLength={20} onChange={e => set({ phone: e.target.value })} placeholder="98XXXXXXXX" /></label></div>
          <div className="row">
            {!change && !s.partner && <BillPicker url={url} value={stay} onChange={setStay} phone={f.phone} />}
            {manager && <label>Price ({d.currency}, VAT included)<input inputMode="decimal" value={f.price} onChange={e => set({ price: e.target.value })} placeholder={String(s.price)} /></label>}
          </div>
          {s.partner && <p className="notice" style={{ margin: 0 }}>{s.partner} (licence {s.licenceNo}) runs this and is paid by the guest, so it doesn&apos;t go on the hotel&apos;s bill.</p>}
          {s.kind === "Trek" && <p className="notice" style={{ margin: 0 }}>Foreign guests need a licensed guide and a trekking permit. The trekking agency arranges both.</p>}
          <label>Note (optional)<input value={f.note} maxLength={300} onChange={e => set({ note: e.target.value })} placeholder="Flight number, seating plan, allergies" /></label>
          <button type="button" className="o-btn primary big" disabled={busy || !f.date || !f.time || !f.name.trim() || !(Number(f.people) >= 1) || (s.per === "Hour" && !(Number(f.hours) >= 1)) || !(unit >= 0)} onClick={save}>
            {busy ? "Saving…" : `${change ? "Save" : "Book"}${total > 0 ? `: ${money(total, d.currency)}` : ""}`}</button>
        </>}
      </div>
    </Sheet>
  );
}

/** One booking or request: who, when, on which bill, and what can happen next. */
export function ServiceBookingSheet({ url, row: r, today, onClose, onChanged, onBill, onChange, toast }: { url: string; row: Row; today: string; onClose: () => void; onChanged: (r: Row, text: string) => void; onBill: (stay: number) => void; onChange: () => void; toast: T }) {
  const { manager } = useOutletScope();
  const [stay, setStay] = useState<number | null>(null);
  const [ending, setEnding] = useState<"decline" | "cancel" | "noShow" | null>(null);
  const [reason, setReason] = useState("");
  const [keep, setKeep] = useState(false);
  const { busy, run } = useSaving(toast);
  const post = (path: string, body: object, text: string) => run(async () => { const x = await call<Row>(`${url}/bookings/${r.id}/${path}`, { method: "POST", body: JSON.stringify(body) }); setEnding(null); onChanged(x, text); });
  const room = r.serviceId === null, begun = r.date <= today;
  const facts: [string, string | null][] = [
    ["When", room ? `${day(r.date, true)} to ${day(r.endDate, true)}, ${count(r.nights ?? 1, "night")}` : `${day(r.date, true)}, ${r.time} to ${r.endDate === r.date ? "" : `${day(r.endDate)}, `}${r.endTime}`],
    ["For", `${count(r.people, room ? "adult" : "person", room ? "adults" : "people")}${r.children ? `, ${count(r.children, "child", "children")}` : ""}`],
    ["Price", r.amount === 0 ? "Free" : `${money(r.amount, r.currency)}, VAT included`],
    ["Run by", r.partner ? `${r.partner}, licence ${r.licenceNo}. The guest pays them.` : null],
    ["Bill", r.bill ? `${r.bill}${r.due !== null ? r.due > 0 ? `, ${money(r.due, r.currency)} to pay` : r.due < 0 ? `, ${money(-r.due, r.currency)} to give back` : ", paid" : ", closed"}` : null],
    ["Email", r.email], ["Note", r.note], [r.status === "Declined" ? "Declined because" : "Reason", r.reason],
  ];
  return (
    <Sheet title={r.what} onClose={onClose}>
      <p className="sub" style={{ margin: 0 }}><BookingPill s={r.status} /> {r.name}{r.phone && <> · <span className="hotel-tel"><a href={`tel:${r.phone}`}>{r.phone}</a></span></>}{r.web ? " · from the website" : ""}</p>
      <div className="o-scroll"><table className="o-table wide"><tbody>{facts.filter(f => f[1]).map(([k, v]) => <tr key={k}><td style={{ width: 90 }}>{k}</td><td><b>{v}</b></td></tr>)}</tbody></table></div>
      {r.status === "Requested" && !ending && <div className="o-form">
        {!room && !r.partner && r.amount > 0 && <BillPicker url={url} value={stay} onChange={setStay} phone={r.phone} />}
        <div className="o-head-actions">
          <button type="button" className="o-btn primary" disabled={busy} onClick={() => post("confirm", { stayId: stay }, room ? "Confirmed. The room is booked under Front desk." : "Confirmed")}><Icon name="Check" size={16} />Confirm</button>
          {!room && <button type="button" className="o-btn" onClick={onChange}><Icon name="Pencil" size={16} />Change</button>}
          <button type="button" className="o-btn danger" onClick={() => setEnding("decline")}>Decline</button></div>
        <span className="hint">The guest sees the answer on their booking page, and by text if your SMS phone is set up.</span></div>}
      {r.status === "Confirmed" && !ending && <div className="o-head-actions">
        {r.stayId && <button type="button" className="o-btn primary" onClick={() => onBill(r.stayId!)}><Icon name="Receipt" size={16} />{room ? "Open the booking" : "Open the bill"}</button>}
        {!room && <>
          {begun && <button type="button" className="o-btn" disabled={busy} onClick={() => post("done", {}, "Marked as done")}><Icon name="Check" size={16} />Done</button>}
          <button type="button" className="o-btn" onClick={onChange}><Icon name="Pencil" size={16} />Change</button>
          {begun && <button type="button" className="o-btn" onClick={() => { setEnding("noShow"); setKeep(true); }}>Didn&apos;t come</button>}
          <button type="button" className="o-btn danger" onClick={() => { setEnding("cancel"); setKeep(false); }}>Cancel it</button></>}
      </div>}
      {r.status !== "Confirmed" && r.status !== "Requested" && r.stayId && <div><button type="button" className="o-btn" onClick={() => onBill(r.stayId!)}><Icon name="Receipt" size={16} />Open the bill</button></div>}
      {ending && <div className="o-form">
        <label>{ending === "decline" ? "Why can't it be done? The guest sees this." : "Why? The guest sees this."}<input autoFocus value={reason} maxLength={200} onChange={e => setReason(e.target.value)} placeholder={ending === "decline" ? "We are full that day" : ""} /></label>
        {ending !== "decline" && r.stayId && <div className="o-field">The {money(r.amount, r.currency)} on their bill<Choice of={[["off", "Take it off"], ["keep", "Leave it on"]]} value={keep ? "keep" : "off"} onChange={v => setKeep(v === "keep")} /></div>}
        {ending !== "decline" && !keep && !r.billOpen && r.stayId && <p className="notice" style={{ margin: 0 }}>This bill is already closed. After cancelling, a manager opens the bill and refunds it.</p>}
        {ending !== "decline" && !keep && begun && !manager && r.stayId && <p className="notice" style={{ margin: 0 }}>Only a manager can take it off the bill on the day.</p>}
        <div className="o-head-actions"><button type="button" className="o-btn danger" disabled={busy || !reason.trim()} onClick={() => ending === "decline" ? post("decline", { reason }, "Declined")
          : post("cancel", { reason, noShow: ending === "noShow", keepCharge: keep }, ending === "noShow" ? "Saved" : "Cancelled")}>{ending === "decline" ? "Decline it" : ending === "noShow" ? "They didn't come" : "Cancel the booking"}</button>
          <button type="button" className="o-btn" onClick={() => setEnding(null)}>Back</button></div></div>}
    </Sheet>
  );
}
