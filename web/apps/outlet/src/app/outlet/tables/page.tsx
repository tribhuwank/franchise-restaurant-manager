"use client";
import { useState } from "react";
import NextLink from "next/link";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, money, money2, PageHead, Pill, Sheet, Tabs, time, Toggle, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { CASH, PayMethod, payBody, payReady, payWords, type Pay } from "@ng/ui/pay-method";

type Table = { id: number; name: string; seats: number; area: string | null; sortOrder: number; active: boolean;
  tab: { id: number; covers: number; openedAt: string; rounds: number; total: number; billing: boolean } | null; call: string | null; callAt: string | null };
type TabLine = { menuItemId: number; name: string; quantity: number; unitPrice: number };
type TabDto = { id: number; tableName: string; covers: number; status: string; openedAt: string; currency: string; remaining: TabLine[]; remainingTotal: number;
  rounds: { id: number; number: number; status: string; lines: { name: string; quantity: number }[] }[]; bills: { id: number; number: number; total: number; paymentMethod: string; status: string }[] };
type Booking = { id: number; code: string; name: string; phone: string; partySize: number; at: string; minutes: number; tableId: number | null; table: string | null; note: string | null; status: string; source: string };
type Wait = { id: number; name: string; phone: string | null; partySize: number; quoteMinutes: number; status: string; addedAt: string; position: number };
type Day = { date: string; bookings: Booking[]; waiting: Wait[]; settings: { bookings: boolean; hours: string; maxParty: number; sms: boolean } };
type Qr = { tableId: number; table: string; url: string; active: boolean };

const TABS = ["Floor", "Bookings", "Waitlist", "Set up"] as const;
type T = ReturnType<typeof useToast>;
const today = () => new Date().toLocaleDateString("en-CA");

/** The dining room: who is sitting where, table bills, bookings, the walk-in waitlist and table setup. */
export default function TablesPage() {
  const scope = useOutletScope();
  const [tab, setTab] = useState<(typeof TABS)[number]>("Floor");
  const toast = useToast();
  const id = scope.outletId;
  const tables = useLoad<Table[]>(id ? `/api/outlets/${id}/tables` : null, 15_000);
  const day = useLoad<Day>(id ? `/api/outlets/${id}/bookings` : null, 30_000);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const busy = tables.data?.filter(t => t.tab).length ?? 0;
  const live = tables.data?.filter(t => t.active).length ?? 0;
  const cur = scope.outlet?.countryCode === "IN" ? "INR" : "NPR";

  return (
    <>
      <PageHead title="Tables & bookings" sub={`${busy} of ${live} tables taken${day.data ? ` · ${day.data.bookings.filter(b => b.status === "Booked").length} bookings still to come today · ${day.data.waiting.length} waiting` : ""}`}>
        <Tabs tabs={TABS} value={tab} onChange={setTab} label="Tables" counts={{ Waitlist: day.data?.waiting.length, Bookings: day.data?.bookings.filter(b => b.status === "Booked").length }} />
      </PageHead>
      {id && tab === "Floor" && <Floor outletId={id} tables={tables} cur={cur} toast={toast} />}
      {id && tab === "Bookings" && <Bookings outletId={id} tables={tables.data ?? []} toast={toast} />}
      {id && tab === "Waitlist" && <Waitlist outletId={id} day={day} tables={tables.data ?? []} toast={toast} />}
      {id && tab === "Set up" && <Setup outletId={id} tables={tables} day={day} toast={toast} />}
      {toast.node}
    </>
  );
}

function Floor({ outletId, tables, cur, toast }: { outletId: number; tables: ReturnType<typeof useLoad<Table[]>>; cur: string; toast: T }) {
  const [open, setOpen] = useState<Table | null>(null);
  const [seat, setSeat] = useState<Table | null>(null);
  const [covers, setCovers] = useState(2);
  if (!tables.data) return tables.error ? <p className="err">{tables.error}</p> : <Loading what="Loading tables" />;
  const list = tables.data.filter(t => t.active);
  if (list.length === 0) return <div className="o-card"><Empty icon="Armchair" title="No tables yet">Add your tables under Set up.</Empty></div>;
  const areas = Array.from(new Set(list.map(t => t.area ?? "Dining room")));
  const doneCall = (t: Table) => call(`/api/outlets/${outletId}/tables/${t.id}/call/done`, { method: "POST" }).then(() => tables.reload()).catch(toast.fail);
  const openTab = async () => {
    if (!seat) return;
    try { await call(`/api/outlets/${outletId}/tables/${seat.id}/tabs`, { method: "POST", body: JSON.stringify({ covers }) }); toast.show(`Table ${seat.name} seated`); setSeat(null); tables.reload(); }
    catch (e) { toast.fail(e); }
  };

  return (
    <>
      {areas.map(a => (
        <section key={a} className="o-card" style={{ marginBottom: 16 }}>
          <div className="o-card-head"><h2>{a}</h2><p>Tap a free table to seat guests, or a busy one to see its bill.</p></div>
          <div className="o-floor">
            {list.filter(t => (t.area ?? "Dining room") === a).map(t => (
              <button key={t.id} type="button" className={`o-tablecard${t.tab ? " busy" : ""}${t.call ? " call" : ""}`} onClick={() => t.tab ? setOpen(t) : setSeat(t)}>
                <small>Table</small><b>{t.name}</b>
                {t.tab ? <><span>{t.tab.covers} guests · {minsAgo(t.tab.openedAt)} min</span><span><b style={{ fontSize: 15 }}>{money(t.tab.total, cur)}</b> · {t.tab.rounds} rounds</span></>
                  : <span style={{ color: "var(--ok)" }}>Free · {t.seats} seats</span>}
                {t.call && <Pill tone="bad">{t.call === "Bill" ? "Wants the bill" : "Calling staff"}</Pill>}
                {t.tab?.billing && <Pill tone="info">Being billed</Pill>}
              </button>
            ))}
          </div>
        </section>
      ))}
      {seat && (
        <Sheet title={`Seat guests at table ${seat.name}`} onClose={() => setSeat(null)}>
          <div className="o-field">How many guests?
            <div className="o-choice">{[1, 2, 3, 4, 5, 6, 8, 10].map(n => <button key={n} type="button" aria-pressed={covers === n} onClick={() => setCovers(n)}>{n}</button>)}</div>
          </div>
          <button type="button" className="o-btn primary big" onClick={openTab}>Seat {covers} guests</button>
          <p className="sub">Then add their dishes from <NextLink href="/outlet/till">Take orders</NextLink> (choose Dine in and this table) or let them order from the table QR code.</p>
        </Sheet>
      )}
      {open?.tab && <TabSheet outletId={outletId} table={open} onClose={() => setOpen(null)} onDone={() => { setOpen(null); tables.reload(); }} onCall={doneCall} toast={toast} />}
    </>
  );
}

function TabSheet({ outletId, table, onClose, onDone, onCall, toast }: { outletId: number; table: Table; onClose: () => void; onDone: () => void; onCall: (t: Table) => void; toast: T }) {
  const tab = useLoad<TabDto>(`/api/outlets/${outletId}/tabs/${table.tab!.id}`);
  const [pay, setPay] = useState<Pay>(CASH);
  const [busy, setBusy] = useState(false);
  const t = tab.data;
  const bill = async () => {
    setBusy(true);
    try {
      await call(`/api/outlets/${outletId}/tabs/${t!.id}/bills`, { method: "POST", body: JSON.stringify({ bills: [payBody(pay)] }) });
      toast.show(`Table ${table.name}: ${payWords(pay).toLowerCase()}`);
      await call(`/api/outlets/${outletId}/tabs/${t!.id}/close`, { method: "POST", body: JSON.stringify({ force: false }) }).catch(() => {});
      onDone();
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  const close = () => call(`/api/outlets/${outletId}/tabs/${t!.id}/close`, { method: "POST", body: JSON.stringify({ force: false }) })
    .then(() => { toast.show(`Table ${table.name} is free`); onDone(); }).catch(toast.fail);

  return (
    <Sheet title={`Table ${table.name}`} onClose={onClose}>
      {!t ? <Loading /> : (
        <>
          <p className="sub">{t.covers} guests since {time(t.openedAt)} · {t.rounds.length} rounds sent to the kitchen</p>
          {table.call && <button type="button" className="o-btn" onClick={() => onCall(table)}><Icon name="Check" size={16} />Seen the call</button>}
          <div className="o-sums" style={{ padding: 0 }}>
            {t.remaining.map(l => <div key={l.menuItemId}><span>{l.quantity} × {l.name}</span><span>{money2(l.unitPrice * l.quantity, t.currency)}</span></div>)}
            <div className="total"><span>Still to pay</span><span>{money2(t.remainingTotal, t.currency)}</span></div>
          </div>
          {t.bills.length > 0 && <p className="sub">Paid already: {t.bills.map(b => `#${b.number} ${money(b.total, t.currency)} (${b.paymentMethod})`).join(", ")}</p>}
          {t.remaining.length > 0 ? (
            <>
              <PayMethod outletId={outletId} total={t.remainingTotal} cur={t.currency} value={pay} onChange={setPay} />
              <button type="button" className="o-btn primary big" disabled={busy || !payReady(pay)} onClick={bill}>{busy ? "Billing…" : `${payWords(pay)}: ${money2(t.remainingTotal, t.currency)}`}</button>
              <p className="sub" style={{ fontSize: 12.5 }}>Splitting a bill and offers are done on the till app.</p>
            </>
          ) : <button type="button" className="o-btn primary big" onClick={close}>Guests have left, free the table</button>}
        </>
      )}
    </Sheet>
  );
}

function Bookings({ outletId, tables, toast }: { outletId: number; tables: Table[]; toast: T }) {
  const [date, setDate] = useState(today);
  const day = useLoad<Day>(`/api/outlets/${outletId}/bookings?date=${date}`);
  const [adding, setAdding] = useState(false);
  const [form, setForm] = useState({ name: "", phone: "", partySize: 2, time: "19:00", note: "" });
  const act = (b: Booking, what: string, body?: object) => call(`/api/outlets/${outletId}/bookings/${b.id}/${what}`, { method: "POST", body: body ? JSON.stringify(body) : undefined })
    .then(() => { toast.show(what === "seat" ? `${b.name} seated` : what === "cancel" ? "Booking cancelled" : "Marked as no-show"); day.reload(); }).catch(toast.fail);
  const add = () => call(`/api/outlets/${outletId}/bookings`, { method: "POST", body: JSON.stringify({ name: form.name, phone: form.phone, partySize: form.partySize,
    at: new Date(`${date}T${form.time}`).toISOString(), note: form.note || null }) })
    .then(() => { toast.show("Booking saved"); setAdding(false); setForm({ name: "", phone: "", partySize: 2, time: "19:00", note: "" }); day.reload(); }).catch(toast.fail);
  const d = day.data;

  return (
    <section className="o-card">
      <div className="o-card-head">
        <div><h2>Bookings</h2><p>From the website and phone calls. Guests get a text reminder two hours before, if the outlet&apos;s SMS phone is set up.</p></div>
        <div className="o-head-actions">
          <input type="date" className="o-input" style={{ width: 160 }} value={date} min={today()} onChange={e => setDate(e.target.value || today())} aria-label="Day" />
          <button type="button" className="o-btn primary" onClick={() => setAdding(true)}><Icon name="Plus" size={16} />Add booking</button>
        </div>
      </div>
      {!d ? <Loading /> : d.bookings.length === 0 ? <Empty icon="CalendarDays" title="No bookings for this day">Add one when a guest calls, or share the booking page on your social media.</Empty> : (
        <div className="o-list">
          {d.bookings.map(b => (
            <div key={b.id} className="o-item">
              <span className="o-avatar">{time(b.at)}</span>
              <div><b>{b.name} · {b.partySize} guests</b><small>{b.phone}{b.table ? ` · table ${b.table}` : ""}{b.note ? ` · ${b.note}` : ""} · {b.source}</small></div>
              {b.status === "Booked" ? (
                <div className="o-head-actions">
                  <select className="o-input" style={{ width: 120 }} defaultValue={b.tableId ?? ""} id={`t${b.id}`} aria-label="Table">
                    <option value="">Any table</option>{tables.filter(t => t.active && !t.tab).map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
                  </select>
                  <button type="button" className="o-btn small primary" onClick={() => { const v = (document.getElementById(`t${b.id}`) as HTMLSelectElement).value; act(b, "seat", { tableId: v ? Number(v) : null }); }}>Seat</button>
                  <button type="button" className="o-btn small" onClick={() => act(b, "no-show")}>No-show</button>
                  <button type="button" className="o-btn small danger" onClick={() => act(b, "cancel")}>Cancel</button>
                </div>
              ) : <Pill tone={b.status === "Seated" ? "ok" : "mute"}>{b.status}</Pill>}
            </div>
          ))}
        </div>
      )}
      {adding && (
        <Sheet title="Add a booking" onClose={() => setAdding(false)}>
          <div className="o-form">
            <label>Name <input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} autoFocus /></label>
            <label>Phone <input inputMode="tel" value={form.phone} onChange={e => setForm({ ...form, phone: e.target.value })} /></label>
            <div className="row">
              <label>Guests <input type="number" min={1} max={50} value={form.partySize} onChange={e => setForm({ ...form, partySize: Number(e.target.value) })} /></label>
              <label>Time <input type="time" value={form.time} onChange={e => setForm({ ...form, time: e.target.value })} /></label>
            </div>
            <label>Note <input value={form.note} onChange={e => setForm({ ...form, note: e.target.value })} placeholder="Birthday, high chair, window seat…" /></label>
            <button type="button" className="o-btn primary big" disabled={!form.name.trim() || !form.phone.trim()} onClick={add}>Save booking for {date}</button>
          </div>
        </Sheet>
      )}
    </section>
  );
}

function Waitlist({ outletId, day, tables, toast }: { outletId: number; day: ReturnType<typeof useLoad<Day>>; tables: Table[]; toast: T }) {
  const [form, setForm] = useState({ name: "", phone: "", partySize: 2 });
  const act = (w: Wait, what: string, body?: object) => call(`/api/outlets/${outletId}/waitlist/${w.id}/${what}`, { method: "POST", body: JSON.stringify(body ?? {}) })
    .then(() => { toast.show(what === "ready" ? `${w.name} told their table is ready` : what === "seat" ? `${w.name} seated` : `${w.name} left`); day.reload(); }).catch(toast.fail);
  const add = () => call(`/api/outlets/${outletId}/waitlist`, { method: "POST", body: JSON.stringify({ name: form.name, phone: form.phone || null, partySize: form.partySize }) })
    .then(() => { toast.show("Added to the waitlist"); setForm({ name: "", phone: "", partySize: 2 }); day.reload(); }).catch(toast.fail);
  const free = tables.filter(t => t.active && !t.tab);
  return (
    <div className="o-grid split">
      <section className="o-card">
        <div className="o-card-head"><h2>Waiting now</h2><p>{free.length} free tables: {free.map(t => t.name).join(", ") || "none"}</p></div>
        {!day.data ? <Loading /> : day.data.waiting.length === 0 ? <Empty icon="Users" title="Nobody is waiting">Add walk-ins here when every table is taken.</Empty> : (
          <div className="o-list">
            {day.data.waiting.map(w => (
              <div key={w.id} className={`o-item${w.status === "Notified" ? " urgent" : ""}`}>
                <span className="o-avatar">{w.position}</span>
                <div><b>{w.name} · {w.partySize} guests</b><small>waiting {minsAgo(w.addedAt)} of ~{w.quoteMinutes} min{w.phone ? ` · ${w.phone}` : ""}{w.status === "Notified" ? " · told table is ready" : ""}</small></div>
                <div className="o-head-actions">
                  {w.status !== "Notified" && w.phone && <button type="button" className="o-btn small" onClick={() => act(w, "ready")}>Text: table ready</button>}
                  <button type="button" className="o-btn small primary" onClick={() => act(w, "seat", { tableId: free[0]?.id ?? null })}>Seat{free[0] ? ` at ${free[0].name}` : ""}</button>
                  <button type="button" className="o-btn small" onClick={() => act(w, "left")}>Left</button>
                </div>
              </div>
            ))}
          </div>
        )}
      </section>
      <section className="o-card">
        <div className="o-card-head"><h2>Add a walk-in</h2></div>
        <div className="o-form">
          <label>Name <input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} /></label>
          <label>Phone (for a text when the table is ready) <input inputMode="tel" value={form.phone} onChange={e => setForm({ ...form, phone: e.target.value })} /></label>
          <div className="o-field">Guests<div className="o-choice">{[1, 2, 3, 4, 5, 6, 8].map(n => <button key={n} type="button" aria-pressed={form.partySize === n} onClick={() => setForm({ ...form, partySize: n })}>{n}</button>)}</div></div>
          <button type="button" className="o-btn primary big" disabled={!form.name.trim()} onClick={add}>Add to waitlist</button>
        </div>
      </section>
    </div>
  );
}

function Setup({ outletId, tables, day, toast }: { outletId: number; tables: ReturnType<typeof useLoad<Table[]>>; day: ReturnType<typeof useLoad<Day>>; toast: T }) {
  const qr = useLoad<{ qrOrdering: boolean; tables: Qr[] } | Qr[]>(`/api/outlets/${outletId}/table-qr`);
  const [edit, setEdit] = useState<Partial<Table> | null>(null);
  const [hours, setHours] = useState<string | null>(null);
  const save = () => {
    const body = JSON.stringify({ name: edit!.name, seats: edit!.seats ?? 4, area: edit!.area || null, sortOrder: edit!.sortOrder ?? 0, active: edit!.active ?? true });
    (edit!.id ? call(`/api/outlets/${outletId}/tables/${edit!.id}`, { method: "PUT", body }) : call(`/api/outlets/${outletId}/tables`, { method: "POST", body }))
      .then(() => { toast.show("Table saved"); setEdit(null); tables.reload(); }).catch(toast.fail);
  };
  const s = day.data?.settings;
  const saveBookings = (b: boolean, h?: string) => call(`/api/outlets/${outletId}/booking-settings`, { method: "PUT", body: JSON.stringify({ bookings: b, hours: h ?? s!.hours, maxParty: s!.maxParty }) })
    .then(() => { toast.show("Booking settings saved"); setHours(null); day.reload(); }).catch(toast.fail);
  const qrList = Array.isArray(qr.data) ? qr.data : qr.data?.tables ?? [];

  return (
    <div className="o-grid split">
      <section className="o-card">
        <div className="o-card-head"><h2>Tables</h2><button type="button" className="o-btn primary" onClick={() => setEdit({ seats: 4, active: true })}><Icon name="Plus" size={16} />Add table</button></div>
        {!tables.data ? <Loading /> : tables.data.length === 0 ? <Empty icon="Armchair" title="No tables yet" /> : (
          <table className="o-table">
            <thead><tr><th>Table</th><th>Area</th><th>Seats</th><th>QR link</th><th /></tr></thead>
            <tbody>{tables.data.map(t => {
              const link = qrList.find(x => x.tableId === t.id)?.url;
              return (
                <tr key={t.id}><td><b>{t.name}</b>{!t.active && <small>switched off</small>}</td><td>{t.area ?? "–"}</td><td>{t.seats}</td>
                  <td>{link ? <a href={link} target="_blank" rel="noreferrer">Open</a> : "–"}</td>
                  <td className="num"><button type="button" className="o-btn small" onClick={() => setEdit(t)}>Edit</button></td></tr>
              );
            })}</tbody>
          </table>
        )}
        <p className="sub" style={{ fontSize: 12.5, marginTop: 10 }}>Head office prints the QR stickers for each table. Each QR link opens the table&apos;s own ordering page.</p>
      </section>
      <section className="o-card">
        <div className="o-card-head"><h2>Bookings</h2></div>
        {!s ? <Loading /> : (
          <>
            <Toggle on={s.bookings} label="Take bookings on the website" help={`Up to ${s.maxParty} guests a booking online; bigger groups call you.`} onChange={on => saveBookings(on)} />
            <div className="o-form" style={{ marginTop: 10 }}>
              <label>Booking hours <input value={hours ?? s.hours} onChange={e => setHours(e.target.value)} placeholder="11:00-21:30" />
                <span className="hint">{s.sms ? "Reminders are texted from the outlet's SMS phone." : "Set up the outlet's SMS phone in the staff app to text reminders."}</span></label>
              {hours !== null && hours !== s.hours && <button type="button" className="o-btn primary" onClick={() => saveBookings(s.bookings, hours)}>Save hours</button>}
            </div>
          </>
        )}
      </section>
      {edit && (
        <Sheet title={edit.id ? `Edit table ${edit.name}` : "Add a table"} onClose={() => setEdit(null)}>
          <div className="o-form">
            <div className="row">
              <label>Name or number <input value={edit.name ?? ""} onChange={e => setEdit({ ...edit, name: e.target.value })} autoFocus /></label>
              <label>Seats <input type="number" min={1} max={30} value={edit.seats ?? 4} onChange={e => setEdit({ ...edit, seats: Number(e.target.value) })} /></label>
            </div>
            <label>Area <input value={edit.area ?? ""} onChange={e => setEdit({ ...edit, area: e.target.value })} placeholder="Dining room, terrace, upstairs…" /></label>
            <Toggle on={edit.active ?? true} label="In use" help="Switch off a table that's being repaired or moved out." onChange={on => setEdit({ ...edit, active: on })} />
            <button type="button" className="o-btn primary big" disabled={!edit.name?.trim()} onClick={save}>Save table</button>
          </div>
        </Sheet>
      )}
    </div>
  );
}
