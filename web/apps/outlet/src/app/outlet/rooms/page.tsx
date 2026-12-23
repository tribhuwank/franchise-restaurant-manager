"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, PageHead, Pill, Sheet, Toggle, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { Choice, count, useSaving, type Board, type Room, type RoomType, type Settings, type T } from "../hotel/kit";

type Report = { currency: string; occupancy: number; averageRate: number; perRoom: number; revenue: number; foodToRooms: number; services: number };

/** The hotel's set-up: switching it on, room types with prices, rooms, and how full it has been. */
export default function RoomsPage() {
  const { outletId: id, unlinked } = useOutletScope();
  const url = `/api/outlets/${id}/hotel`;
  const board = useLoad<Board>(id ? url : null);
  const [type, setType] = useState<RoomType | "new" | null>(null);
  const [room, setRoom] = useState<Room | "new" | null>(null);
  const toast = useToast();
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = board.data;
  if (!id || !b) return board.error ? <p className="err">{board.error}</p> : <Loading what="Loading the rooms" />;
  if (!b.supported) return <><PageHead title="Rooms & prices" sub="For a hotel with a restaurant." /><Empty icon="BedDouble" title="Only in Nepal for now">India taxes rooms at different rates from food, and that isn&apos;t built yet.</Empty></>;
  const saved = (text: string) => { setType(null); setRoom(null); toast.show(text); board.reload(); };

  return (
    <>
      <PageHead title="Rooms & prices" sub="Your room types, their price for a night, and the hotel's rules.">
        {b.settings.on && b.types.length > 0 && <button type="button" className="o-btn primary" onClick={() => setRoom("new")}><Icon name="Plus" size={16} />Add a room</button>}
      </PageHead>
      {b.settings.on && b.rooms.length > 0 && <HotelReport url={url} />}
      <div className="o-grid two">
        <SettingsCard key={JSON.stringify(b.settings)} url={url} s={b.settings} onSaved={saved} toast={toast} />
        {b.settings.on && <section className="o-card"><div className="o-card-head"><div><h2>Room types</h2><p>Prices are for one night and include 13% VAT.</p></div><button type="button" className="o-btn small" onClick={() => setType("new")}><Icon name="Plus" size={14} />Add a type</button></div>
          {b.types.length === 0 ? <Empty icon="Tag" title="Start with a room type">For example Standard, Deluxe or Family.</Empty> : <div className="o-list">{b.types.map(t => (
            <button key={t.id} type="button" className="o-item hotel-row" onClick={() => setType(t)}><div><b>{t.name}</b> {!t.active && <Pill tone="mute">Not sold</Pill>}<small>sleeps {t.sleeps}, {count(t.rooms, "room")}{t.note ? ` · ${t.note}` : ""}</small></div><b>{money(t.rate, b.currency)}</b></button>))}</div>}
        </section>}
      </div>
      {b.settings.on && b.types.length > 0 && <section className="o-card"><div className="o-card-head"><h2>Rooms</h2></div>
        {b.rooms.length === 0 ? <Empty icon="BedDouble" title="No rooms yet">Add each room with its number.</Empty> : <div className="o-floor">{b.rooms.map(r => (
          <button key={r.id} type="button" className={`o-tablecard${r.active && r.state !== "OutOfOrder" ? "" : " off"}`} onClick={() => setRoom(r)}><b>{r.name}</b><small>{r.typeName}{r.floor ? `, ${r.floor}` : ""}</small><small>{!r.active ? "Not used" : r.state === "OutOfOrder" ? `Out of order${r.stateNote ? `: ${r.stateNote}` : ""}` : r.stay ? "Guests inside" : r.state === "Dirty" ? "To clean" : "Ready"}</small></button>))}</div>}
      </section>}
      {type && <TypeSheet url={url} t={type} cur={b.currency} onClose={() => setType(null)} onSaved={saved} toast={toast} />}
      {room && <RoomSheet url={url} r={room} types={b.types} onClose={() => setRoom(null)} onSaved={saved} toast={toast} />}
      {toast.node}
    </>
  );
}

function HotelReport({ url }: { url: string }) {
  const [days, setDays] = useState("30");
  const { data: r } = useLoad<Report>(`${url}/report?days=${days}`);
  if (!r) return null;
  return (
    <section>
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

function SettingsCard({ url, s, onSaved, toast }: { url: string; s: Settings; onSaved: (t: string) => void; toast: T }) {
  const [f, setF] = useState(s);
  const { busy, run } = useSaving(toast);
  const save = (x: Settings, text: string) => run(async () => { await call(`${url}/settings`, { method: "PUT", body: JSON.stringify(x) }); onSaved(text); });
  return (
    <section className="o-card"><div className="o-card-head"><h2>Hotel settings</h2></div>
      <Toggle on={s.on} disabled={busy} label="This outlet has rooms for guests" help="Shows the front desk, the guest register and “Room” as a way to pay at the till." onChange={on => save({ ...f, on }, on ? "Hotel switched on. Reload the page to see it in the menu." : "Hotel switched off")} />
      {s.on && <div className="o-form">
        <Toggle on={f.consent} label="Consent form for adults sharing a room" help="A government notice of 26 Mangsir 2083 asks hotels for it. Keep it on unless your local authority or lawyer says otherwise." onChange={consent => setF({ ...f, consent })} />
        <Toggle on={f.only} label="Hotel only, no restaurant" help="Hides taking orders, tables, deliveries, the kitchen, the menu and stock here and in the phone app. Nothing is deleted, and you can switch it back here. Customers can't order food online, order by table QR or book a table while this is on. Switching it off brings back the ones that were on." onChange={only => setF({ ...f, only })} />
        <div className="row"><label>Check-in from<input type="time" value={f.checkIn} onChange={e => setF({ ...f, checkIn: e.target.value })} /></label><label>Check-out by<input type="time" value={f.checkOut} onChange={e => setF({ ...f, checkOut: e.target.value })} /></label></div>
        <span className="hint">Not for five-star hotels and luxury resorts yet: their 2% luxury fee isn&apos;t in the bill.</span>
        <button type="button" className="o-btn" disabled={busy} onClick={() => save(f, f.only !== s.only ? f.only ? "Saved. The restaurant pages are hidden: reload the page to see it." : "Saved. The restaurant pages are back: reload the page to see them." : "Saved")}>Save the settings</button></div>}
    </section>
  );
}

function TypeSheet({ url, t, cur, onClose, onSaved, toast }: { url: string; t: RoomType | "new"; cur: string; onClose: () => void; onSaved: (t: string) => void; toast: T }) {
  const old = t === "new" ? null : t;
  const [f, setF] = useState({ name: old?.name ?? "", sleeps: String(old?.sleeps ?? 2), rate: old ? String(old.rate) : "", note: old?.note ?? "", active: old?.active ?? true });
  const { busy, run } = useSaving(toast);
  const save = () => run(async () => { await call(`${url}/types${old ? `/${old.id}` : ""}`, { method: old ? "PUT" : "POST", body: JSON.stringify({ ...f, sleeps: Number(f.sleeps), rate: Number(f.rate), note: f.note || null }) }); onSaved("Room type saved"); });
  return (
    <Sheet title={old ? old.name : "Add a room type"} onClose={onClose}><div className="o-form">
      <label>Name<input autoFocus value={f.name} maxLength={40} onChange={e => setF({ ...f, name: e.target.value })} placeholder="Deluxe double" /></label>
      <div className="row"><label>Price for a night ({cur}, VAT included)<input inputMode="decimal" value={f.rate} onChange={e => setF({ ...f, rate: e.target.value })} /></label><label>Sleeps<input type="number" min={1} max={20} value={f.sleeps} onChange={e => setF({ ...f, sleeps: e.target.value })} /></label></div>
      <span className="hint">A new price is for new bookings. Bookings already made keep theirs.</span>
      <label>Note (optional)<input value={f.note} maxLength={200} onChange={e => setF({ ...f, note: e.target.value })} placeholder="Mountain view, attached bathroom" /></label>
      {old && <Toggle on={f.active} label="Can be booked" onChange={active => setF({ ...f, active })} />}
      <button type="button" className="o-btn primary big" disabled={busy || !f.name.trim() || !(Number(f.rate) > 0)} onClick={save}>Save</button>
    </div></Sheet>
  );
}

function RoomSheet({ url, r, types, onClose, onSaved, toast }: { url: string; r: Room | "new"; types: RoomType[]; onClose: () => void; onSaved: (t: string) => void; toast: T }) {
  const old = r === "new" ? null : r;
  const [f, setF] = useState({ name: old?.name ?? "", typeId: old?.typeId ?? types[0].id, floor: old?.floor ?? "", active: old?.active ?? true });
  const [broken, setBroken] = useState(old?.state === "OutOfOrder");
  const [note, setNote] = useState(old?.stateNote ?? "");
  const { busy, run } = useSaving(toast);
  const save = () => run(async () => {
    await call(`${url}/rooms${old ? `/${old.id}` : ""}`, { method: old ? "PUT" : "POST", body: JSON.stringify({ ...f, floor: f.floor || null }) });
    // After a repair the room is cleaned before anyone sleeps in it.
    if (old && broken !== (old.state === "OutOfOrder")) await call(`${url}/rooms/${old.id}/state`, { method: "PUT", body: JSON.stringify({ state: broken ? "OutOfOrder" : "Dirty", note: broken ? note || null : null }) });
    onSaved("Room saved");
  });
  return (
    <Sheet title={old ? `Room ${old.name}` : "Add a room"} onClose={onClose}><div className="o-form">
      <div className="row"><label>Number or name<input autoFocus value={f.name} maxLength={12} onChange={e => setF({ ...f, name: e.target.value })} placeholder="101" /></label><label>Floor (optional)<input value={f.floor} maxLength={20} onChange={e => setF({ ...f, floor: e.target.value })} placeholder="1st floor" /></label></div>
      <div className="o-field">Type<Choice of={types.map(t => [String(t.id), t.name] as const)} value={String(f.typeId)} onChange={v => setF({ ...f, typeId: Number(v) })} /></div>
      {old && <><Toggle on={broken} label="Out of order" help="Can't be booked until it's repaired." onChange={setBroken} />
        {broken && <label>What is wrong?<input value={note} maxLength={200} onChange={e => setNote(e.target.value)} placeholder="Shower leaks" /></label>}
        <Toggle on={f.active} label="Used as a guest room" onChange={active => setF({ ...f, active })} /></>}
      <button type="button" className="o-btn primary big" disabled={busy || !f.name.trim()} onClick={save}>Save</button>
    </div></Sheet>
  );
}
