"use client";
import { useState } from "react";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, PageHead, Tabs, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import NextLink from "next/link";
import { addDays, count, day, type Board } from "../hotel/kit";
import { StaySheet } from "../hotel/stay";
import { BookServiceSheet, ServiceBookingSheet } from "./booking";
import { BookingPill, kindIcon, type Diary, type Row, type Service } from "./kit";
import { Offers, Website } from "./setup";

const TABS = ["Requests", "Diary", "What we offer", "Website"] as const;
type Tab = (typeof TABS)[number];

/** Everything the hotel books besides rooms, and what guests ask for on the website. */
export default function ServicesPage() {
  const { outletId: id, unlinked, manager } = useOutletScope();
  const url = `/api/outlets/${id}/hotel`;
  const board = useLoad<Board>(id ? url : null, 60_000);
  const [from, setFrom] = useState<string | null>(null);
  const diary = useLoad<Diary>(id ? `${url}/bookings?days=7${from ? `&from=${from}` : ""}` : null, 30_000);
  const [tab, setTab] = useState<Tab | null>(null);
  const [open, setOpen] = useState<Row | null>(null);
  const [bill, setBill] = useState<number | null>(null);
  const [booking, setBooking] = useState<{ service?: Service; change?: Row } | null>(null);
  const toast = useToast();
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = board.data, d = diary.data;
  if (!id || !b || !d) return board.error || diary.error ? <p className="err">{board.error ?? diary.error}</p> : <Loading what="Loading the bookings" />;
  if (!b.settings.on) return (
    <>
      <PageHead title="Trips, events & services" sub="Book halls, trips, airport cars and more for your guests." />
      <Empty icon="CalendarCheck" title="The hotel is switched off">{manager ? <NextLink href="/outlet/rooms">Switch it on</NextLink> : "Your manager does this under Rooms & prices."}</Empty>
    </>);
  const changed = (text?: string) => { board.reload(); diary.reload(); if (text) toast.show(text); };
  const shown: Tab = tab ?? (d.requests.length > 0 ? "Requests" : d.services.length > 0 ? "Diary" : "What we offer");
  const sellable = d.services.some(s => s.active);

  return (
    <>
      <PageHead title="Trips, events & services" sub="Everything your hotel books besides rooms, and what guests ask for on the website.">
        {sellable && <button type="button" className="o-btn primary" onClick={() => setBooking({})}><Icon name="Plus" size={16} />New booking</button>}
      </PageHead>
      <Tabs tabs={manager ? TABS : TABS.slice(0, 3)} value={shown} onChange={setTab} label="Bookings" counts={{ Requests: d.requests.length }} />
      {shown === "Requests" && <section className="o-card">
        <div className="o-card-head"><div><h2>Asked for on the website</h2><p>Nothing is held for them until you confirm.</p></div></div>
        {d.requests.length === 0 ? <Empty icon="Inbox" title="No requests waiting">{d.online ? "New ones show up here by themselves." : manager ? "Guests can't book online yet. Switch it on under Website." : "Guests can't book online yet. Your manager can switch it on."}</Empty>
          : <List rows={d.requests} onOpen={setOpen} dated />}
      </section>}
      {shown === "Diary" && <section className="o-card">
        <div className="o-card-head"><h2>{day(d.from)} to {day(addDays(d.from, d.days - 1))}</h2><div className="o-head-actions">
          <button type="button" className="o-btn small" onClick={() => setFrom(addDays(d.from, -7))}>Earlier</button><button type="button" className="o-btn small" onClick={() => setFrom(null)}>Today</button>
          <button type="button" className="o-btn small" onClick={() => setFrom(addDays(d.from, 7))}>Later</button></div></div>
        {d.bookings.length === 0 ? <Empty icon="CalendarDays" title="Nothing booked in this week" /> : <Days d={d} onOpen={setOpen} />}
      </section>}
      {shown === "What we offer" && <Offers url={url} services={d.services} cur={d.currency} onSaved={changed} onBook={service => setBooking({ service })} toast={toast} />}
      {shown === "Website" && manager && <Website url={url} onSaved={changed} toast={toast} />}
      {booking && <BookServiceSheet url={url} d={d} start={booking.service} change={booking.change} onClose={() => setBooking(null)} toast={toast}
        onDone={r => { setBooking(null); changed(booking.change ? "Booking saved" : "Booked"); if (r.stayId && !booking.change) setOpen(r); }} />}
      {open && <ServiceBookingSheet key={open.id} url={url} row={open} today={d.today} onClose={() => setOpen(null)} onChanged={(r, text) => { setOpen(r); changed(text); }}
        onBill={stay => { setOpen(null); setBill(stay); }} onChange={() => { setBooking({ change: open }); setOpen(null); }} toast={toast} />}
      {bill !== null && <StaySheet key={bill} url={url} id={bill} board={b} onClose={() => setBill(null)} onChanged={changed} toast={toast} />}
      {toast.node}
    </>
  );
}

function Days({ d, onOpen }: { d: Diary; onOpen: (r: Row) => void }) {
  // A trek that began before this week shows on the first day.
  const on = (r: Row) => r.date < d.from ? d.from : r.date;
  return [...new Set(d.bookings.map(on))].map(date => (
    <div key={date} style={{ marginBottom: 14 }}><h3 style={{ margin: "0 0 8px" }}>{date === d.today ? "Today" : day(date, true)}</h3><List rows={d.bookings.filter(r => on(r) === date)} onOpen={onOpen} /></div>));
}

function List({ rows, onOpen, dated }: { rows: Row[]; onOpen: (r: Row) => void; dated?: boolean }) {
  const time = (r: Row) => r.nights ? `${day(r.date)}, ${count(r.nights, "night")}` : `${dated || r.date !== r.endDate ? `${day(r.date)}, ` : ""}${r.time}${r.date === r.endDate ? ` to ${r.endTime}` : `, until ${day(r.endDate)}`}`;
  return <div className="o-list">{rows.map(r => (
    <button key={r.id} type="button" className="o-item hotel-row" onClick={() => onOpen(r)} style={["Cancelled", "NoShow", "Declined"].includes(r.status) ? { opacity: .6 } : undefined}>
      <span className="o-avatar"><Icon name={kindIcon(r.kind)} size={18} /></span>
      <div><b>{r.what}</b><small>{time(r)} · {count(r.people + r.children, "person", "people")}</small><small>{r.name}{r.bill && r.bill !== "Own bill" ? ` · on ${r.bill}` : ""}</small></div>
      <div style={{ flex: "none", textAlign: "right" }}><b>{r.amount === 0 ? "Free" : money(r.amount, r.currency)}</b><BookingPill s={r.status} /></div>
    </button>))}</div>;
}
