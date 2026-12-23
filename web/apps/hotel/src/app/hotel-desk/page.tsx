"use client";
import { useState } from "react";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, PageHead, Pill, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import NextLink from "next/link";
import { BookingSheet } from "./front-desk/booking";
import { Choice, count, day, people, type Board, type StayRow } from "./front-desk/kit";
import { StaySheet } from "./front-desk/stay";
import { BookServiceSheet, ServiceBookingSheet } from "./services/booking";
import type { Diary, Row } from "./services/kit";
import { List } from "./services/list";

type Report = { currency: string; occupancy: number; averageRate: number; perRoom: number; revenue: number; foodToRooms: number; services: number };

/** Where the hotel's sign-in lands: who comes and goes today, what is booked, what waits for an answer, and for the manager how full it has been. */
export default function HotelToday() {
  const { outletId: id, unlinked, manager } = useOutletScope();
  const url = `/api/outlets/${id}/hotel`;
  const board = useLoad<Board>(id ? url : null, 30_000);
  const diary = useLoad<Diary>(id ? `${url}/bookings?days=1` : null, 30_000);
  const [stay, setStay] = useState<number | null>(null);
  const [row, setRow] = useState<Row | null>(null);
  const [booking, setBooking] = useState<"room" | "service" | { change: Row } | null>(null);
  const toast = useToast();
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = board.data, d = diary.data;
  if (!id || !b || !d) return board.error || diary.error ? <p className="err">{board.error ?? diary.error}</p> : <Loading what="Loading today" />;
  const rooms = b.rooms.filter(r => r.active), sellable = d.services.some(s => s.active);
  if (!b.settings.on || (rooms.length === 0 && d.services.length === 0)) return (
    <>
      <PageHead title="Today" sub="Your hotel at a glance." />
      <Empty icon="BedDouble" title={b.settings.on ? "Add your rooms first" : "The hotel is switched off"}>{manager ? <NextLink href="/hotel-desk/rooms">{b.settings.on ? "Add room types and rooms" : "Switch it on"}</NextLink> : "Your manager does this under Rooms & prices."}</Empty>
    </>);
  const changed = (text?: string) => { board.reload(); diary.reload(); if (text) toast.show(text); };
  const owed = b.leaving.reduce((sum, s) => sum + Math.max(0, s.due), 0);
  const line = (s: StayRow, action: string) => (
    <button key={s.id} type="button" className="o-item hotel-row" onClick={() => setStay(s.id)}>
      <span className="o-avatar">{s.roomName ?? <Icon name="BedDouble" size={18} />}</span>
      <div><b>{s.guestName}</b><small>{s.typeName} · {people(s)} · {s.depart < b.today && s.status === "InHouse" ? `should have left ${day(s.depart)}` : s.arrive < b.today && s.status === "Booked" ? `expected ${day(s.arrive)}` : count(s.nights, "night")}</small></div>
      <Pill tone="info">{action}</Pill>
    </button>);

  return (
    <>
      <PageHead title="Today" sub={`${day(b.today, true)}. Check-in from ${b.settings.checkIn}, check-out by ${b.settings.checkOut}.`}>
        {sellable && <button type="button" className={`o-btn${rooms.length ? "" : " primary"}`} onClick={() => setBooking("service")}><Icon name="Plus" size={16} />Book a service</button>}
        {rooms.length > 0 && <button type="button" className="o-btn primary" onClick={() => setBooking("room")}><Icon name="Plus" size={16} />Book a room</button>}
      </PageHead>
      {d.requests.length > 0 && <section className="o-card">
        <div className="o-card-head"><div><h2>Waiting for your answer</h2><p>Asked for on the website. Nothing is held for them until you confirm.</p></div></div>
        <List rows={d.requests} onOpen={setRow} dated />
      </section>}
      <div className="o-kpis">
        <div><span>Guests staying</span><b>{b.guests}</b><small>in {count(b.inHouse, "room")}</small></div>
        <div className={b.free ? "good" : ""}><span>Free tonight</span><b>{b.free}</b><small>of {count(rooms.length, "room")}</small></div>
        <div className={b.toClean ? "bad" : ""}><span>To clean</span><b>{b.toClean}</b><small><NextLink href="/hotel-desk/front-desk">before the next guests</NextLink></small></div>
        <div><span>To collect today</span><b>{money(owed, b.currency)}</b><small>from guests who leave</small></div>
        <div className={b.fnmisWaiting ? "bad" : ""}><span>FNMIS waiting</span><b>{b.fnmisWaiting}</b><small><NextLink href="/hotel-desk/guest-register">foreign guests to enter</NextLink></small></div>
      </div>
      <div className="o-grid two">
        <section className="o-card"><div className="o-card-head"><h2>Arriving</h2></div>
          {b.arrivals.length === 0 ? <Empty icon="KeyRound" title="Nobody else today" /> : <div className="o-list">{b.arrivals.map(s => line(s, "Check in"))}</div>}</section>
        <section className="o-card"><div className="o-card-head"><h2>Leaving</h2></div>
          {b.leaving.length === 0 ? <Empty icon="LogOut" title="Nobody leaves today" /> : <div className="o-list">{b.leaving.map(s => line(s, "Check out"))}</div>}</section>
      </div>
      <section className="o-card"><div className="o-card-head"><h2>Trips, events &amp; services today</h2><NextLink className="o-btn small" href="/hotel-desk/services">All bookings</NextLink></div>
        {d.bookings.length === 0 ? <Empty icon="CalendarCheck" title="Nothing booked today" /> : <List rows={d.bookings} onOpen={setRow} />}</section>
      {manager && rooms.length > 0 && <HotelReport url={url} />}

      {booking === "room" && <BookingSheet url={url} board={b} start={{}} onClose={() => setBooking(null)} onDone={s => { setBooking(null); changed("Booked"); if (s.stay.arrive <= b.today) setStay(s.stay.id); }} toast={toast} />}
      {booking !== null && booking !== "room" && <BookServiceSheet url={url} d={d} change={booking === "service" ? undefined : booking.change} onClose={() => setBooking(null)} toast={toast}
        onDone={r => { const isNew = booking === "service"; setBooking(null); changed(isNew ? "Booked" : "Booking saved"); if (r.stayId && isNew) setRow(r); }} />}
      {row && <ServiceBookingSheet key={row.id} url={url} row={row} today={d.today} onClose={() => setRow(null)} onChanged={(r, text) => { setRow(r); changed(text); }}
        onBill={s => { setRow(null); setStay(s); }} onChange={() => { setBooking({ change: row }); setRow(null); }} toast={toast} />}
      {stay !== null && <StaySheet key={stay} url={url} id={stay} board={b} onClose={() => setStay(null)} onChanged={changed} toast={toast} />}
      {toast.node}
    </>
  );
}

function HotelReport({ url }: { url: string }) {
  const [days, setDays] = useState("30");
  const { data: r } = useLoad<Report>(`${url}/report?days=${days}`);
  if (!r) return null;
  return (
    <section aria-label="How the hotel is doing">
      <div style={{ marginBottom: 10 }}><Choice of={[["7", "Last 7 nights"], ["30", "Last 30 nights"], ["90", "Last 90 nights"]]} value={days} onChange={setDays} /></div>
      <div className="o-kpis">
        <div><span>Rooms filled</span><b>{Math.round(r.occupancy * 100)}%</b><small>of all room nights</small></div>
        <div><span>Average night</span><b>{money(r.averageRate, r.currency)}</b><small>before VAT</small></div>
        <div><span>Earned per room</span><b>{money(r.perRoom, r.currency)}</b><small>a night, empty rooms counted</small></div>
        <div><span>Room income</span><b>{money(r.revenue, r.currency)}</b><small>before VAT</small></div>
        <div><span>Trips, events &amp; extras</span><b>{money(r.services, r.currency)}</b><small>today included, with VAT</small></div>
        <div><span>Food put on rooms</span><b>{money(r.foodToRooms, r.currency)}</b><small>today included, counted in restaurant sales</small></div>
      </div>
    </section>
  );
}
