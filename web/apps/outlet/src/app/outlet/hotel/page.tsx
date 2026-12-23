"use client";
import { Suspense, useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, PageHead, Pill, Tabs, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import NextLink from "next/link";
import { useSearchParams } from "next/navigation";
import { BookingSheet } from "./booking";
import { addDays, count, day, people, StatusPill, type Board, type Room, type RoomState, type StayRow, type T } from "./kit";
import { StaySheet } from "./stay";

const TABS = ["Today", "Calendar", "Bookings"] as const;

/** The front desk: who arrives and leaves today, every room at a glance, the coming days, and all bookings. */
export default function HotelPage() {
  return <Suspense><FromSearch /></Suspense>;
}

/** The search box at the top sends people here with ?q=, also when they are here already. */
function FromSearch() {
  const q = useSearchParams().get("q") ?? "";
  return <Desk key={q} find={q} />;
}

function Desk({ find }: { find: string }) {
  const { outletId: id, unlinked, manager } = useOutletScope();
  const url = `/api/outlets/${id}/hotel`;
  const board = useLoad<Board>(id ? url : null, 30_000);
  const [tab, setTab] = useState<(typeof TABS)[number]>(find ? "Bookings" : "Today");
  const [open, setOpen] = useState<number | null>(null);
  const [booking, setBooking] = useState<{ roomId?: number; typeId?: number; arrive?: string } | null>(null);
  const [changes, setChanges] = useState(0);
  const toast = useToast();
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = board.data;
  if (!id || !b) return board.error ? <p className="err">{board.error}</p> : <Loading what="Loading the front desk" />;
  if (!b.settings.on || b.rooms.length === 0) return (
    <>
      <PageHead title="Front desk" sub="Rooms, bookings and check-in for a hotel." />
      <Empty icon="BedDouble" title={b.settings.on ? "Add your rooms first" : "The hotel is switched off"}>{manager ? <NextLink href="/outlet/rooms">{b.settings.on ? "Add room types and rooms" : "Switch it on"}</NextLink> : "Your manager does this under Rooms & prices."}</Empty>
    </>);
  const changed = () => { board.reload(); setChanges(n => n + 1); };

  return (
    <>
      <PageHead title="Front desk" sub={`${day(b.today, true)}. Check-in from ${b.settings.checkIn}, check-out by ${b.settings.checkOut}.`}>
        <button type="button" className="o-btn primary" onClick={() => setBooking({})}><Icon name="Plus" size={16} />Book a room</button>
      </PageHead>
      {b.requests > 0 && <p className="notice" style={{ margin: 0 }}>{count(b.requests, "request")} from the website {b.requests === 1 ? "is" : "are"} waiting. <NextLink href="/outlet/services">Answer {b.requests === 1 ? "it" : "them"}</NextLink></p>}
      <Tabs tabs={TABS} value={tab} onChange={setTab} label="Front desk" />
      {tab === "Today" && <Today url={url} b={b} onOpen={setOpen} onBook={r => setBooking({ roomId: r.id, typeId: r.typeId })} onChanged={changed} toast={toast} />}
      {tab === "Calendar" && <Calendar key={changes} url={url} today={b.today} onOpen={setOpen} onBook={(r, arrive) => setBooking({ roomId: r.id, typeId: r.typeId, arrive })} />}
      {tab === "Bookings" && <Bookings key={changes} url={url} find={find} onOpen={setOpen} />}
      {booking && <BookingSheet url={url} board={b} start={booking} onClose={() => setBooking(null)} onDone={s => { setBooking(null); toast.show("Booked"); changed(); if (s.stay.arrive <= b.today) setOpen(s.stay.id); }} toast={toast} />}
      {open !== null && <StaySheet key={open} url={url} id={open} board={b} onClose={() => setOpen(null)} onChanged={changed} toast={toast} />}
      {toast.node}
    </>
  );
}

function Today({ url, b, onOpen, onBook, onChanged, toast }: { url: string; b: Board; onOpen: (id: number) => void; onBook: (r: Room) => void; onChanged: () => void; toast: T }) {
  const rooms = b.rooms.filter(r => r.active);
  const mark = (r: Room, state: RoomState) => call(`${url}/rooms/${r.id}/state`, { method: "PUT", body: JSON.stringify({ state }) }).then(() => { toast.show(`Room ${r.name} is clean`); onChanged(); }).catch(toast.fail);
  const line = (s: StayRow, action: string) => (
    <button key={s.id} type="button" className="o-item hotel-row" onClick={() => onOpen(s.id)}>
      <span className="o-avatar">{s.roomName ?? <Icon name="BedDouble" size={18} />}</span>
      <div><b>{s.guestName}</b><small>{s.typeName} · {people(s)} · {s.depart < b.today && s.status === "InHouse" ? `should have left ${day(s.depart)}` : s.arrive < b.today && s.status === "Booked" ? `expected ${day(s.arrive)}` : count(s.nights, "night")}</small></div>
      <Pill tone="info">{action}</Pill>
    </button>);
  return (
    <>
      <div className="o-kpis">
        <div><span>Guests staying</span><b>{b.guests}</b><small>in {count(b.inHouse, "room")}</small></div>
        <div className={b.free ? "good" : ""}><span>Free tonight</span><b>{b.free}</b><small>of {count(rooms.length, "room")}</small></div>
        <div className={b.toClean ? "bad" : ""}><span>To clean</span><b>{b.toClean}</b><small>before the next guests</small></div>
        <div className={b.fnmisWaiting ? "bad" : ""}><span>FNMIS waiting</span><b>{b.fnmisWaiting}</b><small><NextLink href="/outlet/guest-register">foreign guests to enter</NextLink></small></div>
      </div>
      <div className="o-grid two">
        <section className="o-card"><div className="o-card-head"><h2>Arriving</h2></div>
          {b.arrivals.length === 0 ? <Empty icon="KeyRound" title="Nobody else today" /> : <div className="o-list">{b.arrivals.map(s => line(s, "Check in"))}</div>}</section>
        <section className="o-card"><div className="o-card-head"><h2>Leaving</h2></div>
          {b.leaving.length === 0 ? <Empty icon="LogOut" title="Nobody leaves today" /> : <div className="o-list">{b.leaving.map(s => line(s, "Check out"))}</div>}</section>
      </div>
      <section className="o-card"><div className="o-card-head"><div><h2>Rooms</h2><p>Tap a room to open its guests or to book it.</p></div></div>
        <div className="o-floor">{rooms.map(r => (
          <div key={r.id} className={`o-tablecard${r.stay ? " busy" : ""}${r.state === "OutOfOrder" ? " off" : ""} hotel-room`}>
            <button type="button" onClick={() => r.stay ? onOpen(r.stay.id) : onBook(r)} disabled={r.state === "OutOfOrder"} aria-label={`Room ${r.name}`}>
              <b>{r.name}</b><small>{r.typeName}</small>
              {r.stay ? <span><strong>{r.stay.guestName}</strong><small>until {day(r.stay.depart)}{r.stay.due > 0 ? ` · owes ${money(r.stay.due, b.currency)}` : ""}</small></span>
                : <span><small>{r.state === "OutOfOrder" ? r.stateNote ?? "Out of order" : r.nextArrive ? `Kept for ${day(r.nextArrive)}` : "Free"}</small></span>}
            </button>
            {r.state === "Dirty" && <button type="button" className="o-btn small" onClick={() => mark(r, "Clean")}><Icon name="Sparkles" size={14} />Mark clean</button>}
          </div>))}</div>
      </section>
    </>
  );
}

type Cal = { from: string; days: number; rooms: Room[]; stays: StayRow[] };

/** Two weeks of rooms: a bar for each stay, a tap on an empty night to book it. */
function Calendar({ url, today, onOpen, onBook }: { url: string; today: string; onOpen: (id: number) => void; onBook: (r: Room, arrive: string) => void }) {
  const [from, setFrom] = useState(today);
  const cal = useLoad<Cal>(`${url}/calendar?from=${from}&days=14`);
  const c = cal.data;
  if (!c) return cal.error ? <p className="err">{cal.error}</p> : <Loading what="Loading the calendar" />;
  const dates = Array.from({ length: c.days }, (_, i) => addDays(c.from, i)), end = addDays(c.from, c.days);
  const bar = (s: StayRow, row?: number) => {
    // Someone still here past their leaving day is in the room tonight too.
    const until = s.status === "InHouse" && s.depart <= today ? addDays(today, 1) : s.depart;
    const a = Math.max(0, dates.indexOf(s.arrive)), z = until >= end ? c.days : dates.indexOf(until);
    return <button key={s.id} type="button" className={`hotel-bar ${s.status}`} style={{ gridColumn: `${a + 2} / ${Math.max(a + 1, z) + 2}`, gridRow: row }} onClick={() => onOpen(s.id)} title={s.guestName}>{s.guestName}</button>;
  };
  const loose = c.stays.filter(s => s.roomId === null);
  const cols = { gridTemplateColumns: `96px repeat(${c.days}, minmax(52px, 1fr))` };
  return (
    <section className="o-card">
      <div className="o-card-head"><h2>{day(c.from)} to {day(addDays(end, -1))}</h2><div className="o-head-actions">
        <button type="button" className="o-btn small" onClick={() => setFrom(addDays(from, -7))}>Earlier</button><button type="button" className="o-btn small" onClick={() => setFrom(today)}>Today</button><button type="button" className="o-btn small" onClick={() => setFrom(addDays(from, 7))}>Later</button></div></div>
      <div className="o-scroll"><div className="hotel-cal">
        <div className="hotel-days head" style={cols}><b>Room</b>{dates.map(d => <span key={d} className={d === today ? "now" : undefined}>{new Date(`${d}T00:00:00Z`).toLocaleDateString("en-IN", { weekday: "short", timeZone: "UTC" })}<b>{Number(d.slice(8))}</b></span>)}</div>
        {c.rooms.map(r => <div key={r.id} className="hotel-days" style={cols}><b>{r.name}<small>{r.typeName}</small></b>
          {dates.map((d, i) => <button key={d} type="button" className="hotel-night" style={{ gridColumn: i + 2, gridRow: 1 }} disabled={d < today} onClick={() => onBook(r, d)} aria-label={`Book room ${r.name} on ${day(d)}`} />)}
          {c.stays.filter(s => s.roomId === r.id).map(s => bar(s, 1))}</div>)}
        {loose.map((s, i) => <div key={s.id} className="hotel-days" style={cols}><b>{i === 0 ? "No room yet" : ""}<small>{s.typeName}</small></b>{bar(s, 1)}</div>)}
      </div></div>
    </section>
  );
}

const SHOW = [["Booked", "Coming"], ["InHouse", "Staying"], ["CheckedOut", "Left"], ["Cancelled", "Cancelled"], ["NoShow", "Didn't come"]] as const;

function Bookings({ url, find, onOpen }: { url: string; find: string; onOpen: (id: number) => void }) {
  const [status, setStatus] = useState<string>("Booked");
  const [q, setQ] = useState(find);
  const list = useLoad<StayRow[]>(`${url}/stays?${q.trim() ? `q=${encodeURIComponent(q.trim())}` : `status=${status}`}`);
  return (
    <section className="o-card">
      <div className="o-card-head"><div className="o-choice">{SHOW.map(([s, label]) => <button key={s} type="button" aria-pressed={!q.trim() && status === s} onClick={() => { setStatus(s); setQ(""); }}>{label}</button>)}</div>
        <input className="o-input" value={q} onChange={e => setQ(e.target.value)} placeholder="Name, phone or booking no." aria-label="Find a booking" /></div>
      {!list.data ? list.error ? <p className="err">{list.error}</p> : <Loading /> : list.data.length === 0 ? <Empty icon="CalendarDays" title="No bookings here" /> : (
        <div className="o-scroll"><table className="o-table stack">
          <thead><tr><th>Guest</th><th>Room</th><th>Dates</th><th className="hide-sm">Came through</th><th className="num">Total</th></tr></thead>
          <tbody>{list.data.map(s => <tr key={s.id} className="click" onClick={() => onOpen(s.id)}><td><b>{s.guestName}</b><small>{s.phone ?? people(s)}</small></td><td>{s.roomName ?? s.typeName} <StatusPill s={s.status} /></td>
            <td>{day(s.arrive)} to {day(s.depart)}<small>{count(s.nights, "night")}</small></td><td className="hide-sm">{s.source}</td><td className="num"><b>{money(s.total, s.currency)}</b>{s.due > 0 && <small>{money(s.due, s.currency)} to pay</small>}</td></tr>)}</tbody>
        </table></div>)}
    </section>
  );
}
