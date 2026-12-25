"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Loading, money2, Pill, Sheet, Tabs, useLoad, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { InvoicePart } from "@ng/ui/invoice";
import { BookingSheet } from "./booking";
import { GuestForm } from "./guest";
import { Choice, count, country, day, ID_TYPES, MEALS, methodName, MoneyFields, moneyBody, moneyReady, NO_MONEY, people, printCard, printText, StatusPill, useSaving,
  type Board, type Guest, type Money, type Stay, type T, type Vacancy } from "./kit";

const TABS = ["Guests", "Bill"] as const;
type Post = (path: string, body: object, done: string) => Promise<boolean>;
type Part = { url: string; s: Stay; board: Board; post: Post; busy: boolean };

/** Everything about one stay: who is in the room, their bill, and checking in and out. */
export function StaySheet({ url, id, board, onClose, onChanged, toast }: { url: string; id: number; board: Board; onClose: () => void; onChanged: () => void; toast: T }) {
  const st = useLoad<Stay>(`${url}/stays/${id}`);
  const { outlet } = useOutletScope();
  const [tab, setTab] = useState<(typeof TABS)[number] | null>(null);
  const [changing, setChanging] = useState(false);
  const { busy, run } = useSaving(toast);
  const s = st.data;
  if (!s) return <Sheet title="Stay" onClose={onClose}>{st.error ? <p className="err">{st.error}</p> : <Loading />}</Sheet>;
  const r = s.stay, cur = r.currency;
  const open = r.status === "Booked" || r.status === "InHouse";
  const shown = tab ?? (r.status === "Booked" ? "Guests" : "Bill");
  const post: Post = (path, body, done) => run(async () => {
    st.setData(await call<Stay>(`${url}/stays/${id}${path}`, { method: "POST", body: JSON.stringify(body) }));
    toast.show(done); onChanged();
  });
  const refresh = () => { st.reload(); onChanged(); };
  const print = (ok: boolean) => { if (!ok) toast.show("The browser blocked the print window. Allow pop-ups for this site.", true); };
  const part = { url, s, board, post, busy };

  if (changing) return <BookingSheet url={url} board={board} stay={s} onClose={() => setChanging(false)} onDone={x => { st.setData(x); setChanging(false); toast.show("Booking saved"); onChanged(); }} toast={toast} />;
  return (
    <Sheet title={r.visit ? `Bill: ${r.guestName}` : r.roomName ? `Room ${r.roomName}: ${r.guestName}` : r.guestName} onClose={onClose} wide>
      <div>
        <p className="sub" style={{ margin: 0 }}>{r.visit ? <>{r.status === "Booked" ? <Pill tone="info">Open</Pill> : r.status === "CheckedOut" ? <Pill tone="mute">Closed</Pill> : <StatusPill s={r.status} />} Trips, events and services, without a room</> : <><StatusPill s={r.status} /> {r.typeName} · {day(r.arrive, true)} to {day(r.depart, true)}, {count(r.nights, "night")} · {people(r)} · {MEALS[r.meals]} · {r.source}{s.sourceRef ? ` ${s.sourceRef}` : ""}</>}</p>
        {r.phone && <p className="sub hotel-tel" style={{ margin: "4px 0 0" }}><a href={`tel:${r.phone}`}>{r.phone}</a></p>}
        {r.note && <p className="notice" style={{ margin: "8px 0 0" }}>{r.note}</p>}
        {s.cancelReason && <p className="sub" style={{ margin: "4px 0 0" }}>Why: {s.cancelReason}</p>}
      </div>
      <div className="o-head-actions">
        {open && !r.visit && <button type="button" className="o-btn" onClick={() => setChanging(true)}><Icon name="Pencil" size={16} />{r.status === "Booked" ? "Change" : "Stay longer or shorter"}</button>}
        {s.guests.length > 0 && <button type="button" className="o-btn" onClick={() => print(printCard(s, { name: outlet?.name ?? "", address: outlet?.city ?? "" }, board.settings))}><Icon name="Printer" size={16} />Registration card</button>}
        {(r.visit || r.status !== "Booked") && <button type="button" className="o-btn" onClick={() => print(printText("Guest bill", s.text))}><Icon name="Receipt" size={16} />Print the bill</button>}
      </div>
      {!r.visit && <Tabs tabs={TABS} value={shown} onChange={setTab} label="Stay" counts={{ Guests: s.guests.length }} />}
      {shown === "Guests" && !r.visit ? <Guests {...part} toast={toast} refresh={refresh} /> : <Bill {...part} cur={cur} toast={toast} />}
    </Sheet>
  );
}

function Guests({ url, s, board, post, busy, toast, refresh }: Part & { toast: T; refresh: () => void }) {
  const { manager } = useOutletScope();
  const r = s.stay, open = r.status === "Booked" || r.status === "InHouse";
  const short = r.adults + r.children - s.guests.length;
  const [edit, setEdit] = useState<Guest | "new" | null>(null);
  const [visitor, setVisitor] = useState<{ name: string; phone: string; idType: string; idNumber: string } | null>(null);
  const { busy: saving, run } = useSaving(toast);
  const adding = edit === "new" || (edit === null && r.status === "Booked" && short > 0);
  const act = (work: () => Promise<unknown>, done: string) => run(async () => { await work(); toast.show(done); refresh(); });
  const reveal = (g: Guest) => run(async () => {
    const d = await call<{ idType: string; idNumber: string }>(`${url}/guests/${g.id}/document`, { method: "POST" });
    toast.show(`${g.name}, ${d.idType}: ${d.idNumber}`);
  });

  return (
    <>
      {s.guests.map(g => edit !== "new" && edit?.id === g.id
        ? <div key={g.id} className="o-recipe-sec"><GuestForm url={url} stayId={r.id} guest={g} today={board.today} toast={toast} onCancel={() => setEdit(null)} onDone={() => { setEdit(null); refresh(); }} /></div>
        : <div key={g.id} className="o-item" style={{ flexWrap: "wrap" }}>
            <span className="o-avatar"><Icon name={g.minor ? "Users" : "UserPlus"} size={18} /></span>
            <div style={{ minWidth: 180 }}><b>{g.name}</b> {g.minor && <Pill tone="warn">Under 18</Pill>}
              <small>{g.erased ? "Details removed" : `${country(g.nationality)} · ${g.idType} ${g.idNumber}${g.phone ? ` · ${g.phone}` : ""}${g.address ? ` · ${g.address}` : ""}`}</small>
              {g.minor && g.guardianName && <small>{g.guardianRelation}: {g.guardianName}{g.guardianPhone ? `, ${g.guardianPhone}` : ""}{g.guardianAgreed ? ", agreed by phone" : ""}</small>}</div>
            {!g.erased && <div className="o-head-actions" style={{ flex: "none" }}>
              {g.nationality !== "NP" && r.status !== "Booked" && (g.fnmisAt ? <Pill tone="ok">In FNMIS</Pill>
                : <button type="button" className="o-btn small" disabled={saving} onClick={() => act(() => call(`${url}/guests/${g.id}/fnmis`, { method: "PUT", body: JSON.stringify({ done: true }) }), "Marked as entered in FNMIS")}>Mark FNMIS done</button>)}
              {manager && <button type="button" className="o-btn small" disabled={saving} onClick={() => reveal(g)}>Show number</button>}
              {(manager || open) && <button type="button" className="o-btn small" onClick={() => setEdit(g)}>Change</button>}
              {r.status === "Booked" && <button type="button" className="o-btn small danger" disabled={saving} onClick={() => act(() => call(`${url}/guests/${g.id}`, { method: "DELETE" }), "Taken off")}>Remove</button>}
            </div>}
          </div>)}
      {adding && <div className="o-recipe-sec"><h3>{short > 0 ? `Guest ${s.guests.length + 1} of ${r.adults + r.children}` : "Another guest"}</h3>
        <GuestForm key={s.guests.length} url={url} stayId={r.id} today={board.today} first={s.guests.length === 0 ? { name: r.guestName, phone: r.phone } : undefined} toast={toast}
          onCancel={edit === "new" ? () => setEdit(null) : undefined} onDone={() => { setEdit(null); refresh(); }} /></div>}
      {open && !adding && <div><button type="button" className="o-btn" onClick={() => setEdit("new")}><Icon name="Plus" size={16} />Add a guest</button></div>}
      {r.status === "Booked" && <CheckIn url={url} s={s} board={board} post={post} busy={busy} />}
      {r.status !== "Booked" && (s.visitors.length > 0 || r.status === "InHouse") && <div className="o-recipe-sec"><h3>Visitors to the room</h3>
        {s.visitors.map(v => <div key={v.id} className="o-item"><div><b>{v.name}</b><small>{v.phone} · {v.idType} {v.idNumber} · came {when(v.arrivedAt)}{v.leftAt ? `, left ${when(v.leftAt)}` : ""}</small></div>
          {!v.leftAt && <button type="button" className="o-btn small" disabled={saving} onClick={() => act(() => call(`${url}/visitors/${v.id}/left`, { method: "POST" }), "Saved")}>Left now</button>}</div>)}
        {visitor ? <div className="o-form"><div className="row">
            <label>Name<input value={visitor.name} maxLength={80} onChange={e => setVisitor({ ...visitor, name: e.target.value })} /></label>
            <label>Phone<input inputMode="tel" value={visitor.phone} maxLength={20} onChange={e => setVisitor({ ...visitor, phone: e.target.value })} /></label>
            <label>Document<select value={visitor.idType} onChange={e => setVisitor({ ...visitor, idType: e.target.value })}>{ID_TYPES.map(t => <option key={t}>{t}</option>)}</select></label>
            <label>Number on it<input value={visitor.idNumber} maxLength={40} autoComplete="off" onChange={e => setVisitor({ ...visitor, idNumber: e.target.value })} /></label></div>
            <div className="o-head-actions"><button type="button" className="o-btn primary" disabled={saving || !visitor.name.trim() || !visitor.phone.trim() || !visitor.idNumber.trim()}
              onClick={() => act(() => call(`${url}/stays/${r.id}/visitors`, { method: "POST", body: JSON.stringify(visitor) }), "Visitor recorded").then(ok => { if (ok) setVisitor(null); })}>Record the visitor</button>
              <button type="button" className="o-btn" onClick={() => setVisitor(null)}>Cancel</button></div></div>
          : r.status === "InHouse" && <div><button type="button" className="o-btn small" onClick={() => setVisitor({ name: "", phone: "", idType: "Citizenship", idNumber: "" })}>Somebody is visiting</button></div>}
      </div>}
    </>
  );
}

function CheckIn({ url, s, board, post, busy }: Part) {
  const r = s.stay, early = r.arrive > board.today;
  const free = useLoad<Vacancy[]>(`${url}/free?from=${r.arrive}&to=${r.depart}&stayId=${r.id}`);
  const [room, setRoom] = useState<number | null>(r.roomId);
  const [consent, setConsent] = useState(false);
  const [all, setAll] = useState(false);
  const ids = new Set(free.data?.filter(v => all || v.typeId === r.typeId).flatMap(v => v.roomIds));
  const rooms = board.rooms.filter(x => x.active && (ids.has(x.id) || x.id === r.roomId));
  const rest = s.missing.filter(m => !m.includes("consent form"));
  const needsConsent = s.missing.length > rest.length;
  return (
    <div className="o-recipe-sec"><h3>Check in</h3>
      {early ? <p className="sub" style={{ margin: 0 }}>This booking starts on {day(r.arrive, true)}. If they came early, change the first night.</p> : <>
        <div className="o-field">Room
          <div className="o-choice">{rooms.map(x => <button key={x.id} type="button" disabled={x.state !== "Clean" || !!x.stay} aria-pressed={room === x.id} onClick={() => setRoom(x.id)}>{x.name}{x.stay ? ", guests inside" : x.state === "Dirty" ? ", to clean" : x.state === "OutOfOrder" ? ", out of order" : all ? `, ${x.typeName}` : ""}</button>)}
            {!all && <button type="button" onClick={() => setAll(true)}>Other types</button>}</div>
          {rooms.length === 0 && free.data && <span className="hint">No {r.typeName} room is free. Look at the other types.</span>}
        </div>
        {rest.map(m => <p key={m} className="notice" style={{ margin: 0 }}>{m}</p>)}
        {needsConsent && <label className="o-check"><input type="checkbox" checked={consent} onChange={e => setConsent(e.target.checked)} style={{ width: 22, height: 22 }} />
          <div><b>Every adult has signed the consent form</b><p className="sub" style={{ margin: "2px 0 0" }}>Print the registration card above and have each adult sign it.</p></div></label>}
        <button type="button" className="o-btn primary big" disabled={busy || !room || rest.length > 0 || (needsConsent && !consent)} onClick={() => post("/check-in", { roomId: room, consent }, "Checked in")}><Icon name="KeyRound" size={18} />Check in</button>
      </>}
      <Cancel s={s} board={board} post={post} busy={busy} />
    </div>
  );
}

function Cancel({ s, board, post, busy }: Omit<Part, "url">) {
  const [on, setOn] = useState(false);
  const [f, setF] = useState({ reason: "", noShow: false, keep: "", back: "Cash" });
  const { manager } = useOutletScope();
  const paid = s.stay.paid, keep = Number(f.keep || 0);
  if (paid !== 0 && !manager) return <p className="sub" style={{ margin: 0 }}>They have paid {money2(paid, s.stay.currency)}, so a manager cancels this booking.</p>;
  if (!on) return <div><button type="button" className="o-btn small danger" onClick={() => setOn(true)}>{s.stay.visit ? "Close this empty bill" : "Cancel the booking"}</button></div>;
  return (
    <div className="o-form">
      <Choice of={[["no", "They cancelled"], ["yes", "They didn't come"]]} value={f.noShow ? "yes" : "no"} onChange={v => setF({ ...f, noShow: v === "yes" })} />
      <label>Why?<input value={f.reason} maxLength={200} onChange={e => setF({ ...f, reason: e.target.value })} /></label>
      {paid > 0 && <><label>Keep as a cancellation charge (they paid {money2(paid, s.stay.currency)})<input inputMode="decimal" value={f.keep} placeholder="0" onChange={e => setF({ ...f, keep: e.target.value })} /></label>
        {paid - keep > 0 && <div className="o-field">Give back {money2(paid - keep, s.stay.currency)} by<Choice of={board.paymentMethods.map(m => [m, methodName(m)] as const)} value={f.back} onChange={back => setF({ ...f, back })} /></div>}
        <span className="hint">What you keep includes VAT and gets a tax invoice.</span></>}
      <div className="o-head-actions"><button type="button" className="o-btn danger" disabled={busy || !f.reason.trim() || keep < 0 || keep > paid} onClick={() => post("/cancel", { reason: f.reason, noShow: f.noShow, keep, giveBackMethod: paid - keep > 0 ? f.back : null }, "Booking cancelled")}>Cancel the booking</button>
        <button type="button" className="o-btn" onClick={() => setOn(false)}>Keep it</button></div>
    </div>
  );
}

function Bill({ url, s, board, post, busy, cur, toast }: Part & { cur: string; toast: T }) {
  const { outletId, manager } = useOutletScope();
  const r = s.stay, open = r.status === "Booked" || r.status === "InHouse";
  const [mode, setMode] = useState<"extra" | "discount" | "pay" | "back" | "move" | "out" | "refund" | null>(null);
  const [text, setText] = useState("");
  const [n, setN] = useState("1");
  const [m, setM] = useState<Money>(NO_MONEY);
  const [room, setRoom] = useState<number | null>(null);
  const start = (x: typeof mode, amount = "") => { setMode(x); setText(""); setN("1"); setM({ ...NO_MONEY, amount }); };
  const done = (ok: boolean) => { if (ok) setMode(null); };
  const ready = board.rooms.filter(x => x.active && x.state === "Clean" && !x.stay && x.id !== r.roomId);
  const buttons = (label: string, ok: boolean, go: () => Promise<boolean>, danger = false) => <div className="o-head-actions">
    <button type="button" className={`o-btn ${danger ? "danger" : "primary"}`} disabled={busy || !ok} onClick={() => go().then(done)}>{label}</button><button type="button" className="o-btn" onClick={() => setMode(null)}>Cancel</button></div>;

  return (
    <>
      <div className="o-scroll"><table className="o-table wide"><tbody>
        {s.lines.map((l, i) => <tr key={l.id ?? `n${i}`} style={l.voided ? { opacity: .5, textDecoration: "line-through" } : undefined}>
          <td>{l.quantity > 1 ? `${l.quantity} × ` : ""}{l.text}<small>{l.at ? [when(l.at), l.reference, l.by].filter(Boolean).join(" · ") : `${money2(r.rate, cur)} a night`}</small></td>
          <td className="num" style={{ color: l.amount < 0 ? "var(--ok)" : undefined }}>{l.amount < 0 ? "−" : ""}{money2(Math.abs(l.amount), cur)}
            {manager && open && !l.voided && (l.kind === "Extra" || l.kind === "Discount") && <><br /><button type="button" className="o-btn small" disabled={busy} onClick={() => post(`/lines/${l.id}/undo`, {}, "Taken off")}>Take off</button></>}</td></tr>)}
        <tr><td><b>Total</b><small>includes {money2(s.tax, cur)} VAT</small></td><td className="num"><b>{money2(r.total, cur)}</b></td></tr>
        <tr><td><b>{r.due < 0 ? "To give back" : "Left to pay"}</b><small>paid {money2(r.paid, cur)}</small></td><td className="num"><b>{money2(Math.abs(r.due), cur)}</b></td></tr>
      </tbody></table></div>

      {open && !mode && <div className="o-head-actions">
        {(r.status === "InHouse" || r.visit) && <button type="button" className="o-btn primary" onClick={() => start("out")}><Icon name={r.visit ? "Receipt" : "LogOut"} size={16} />{r.visit ? "Settle the bill" : "Check out"}</button>}
        <button type="button" className="o-btn" onClick={() => start("pay", r.due > 0 ? String(r.due) : "")}><Icon name="Banknote" size={16} />Take a payment</button>
        <button type="button" className="o-btn" onClick={() => start("extra")}><Icon name="Plus" size={16} />Add an extra</button>
        {manager && <button type="button" className="o-btn" onClick={() => start("discount")}>Discount</button>}
        {manager && r.paid > 0 && <button type="button" className="o-btn" onClick={() => start("back")}>Give money back</button>}
        {r.status === "InHouse" && <button type="button" className="o-btn" onClick={() => start("move")}>Move room</button>}
      </div>}
      {r.visit && open && !mode && r.total <= 0 && <Cancel s={s} board={board} post={post} busy={busy} />}
      {mode === "extra" && <div className="o-form"><div className="row"><label>What<input value={text} maxLength={80} onChange={e => setText(e.target.value)} placeholder="Laundry, airport pickup, extra bed" /></label>
        <label>Price each ({cur}, VAT included)<input inputMode="decimal" value={m.amount} onChange={e => setM({ ...m, amount: e.target.value })} /></label><label>How many<input type="number" min={1} value={n} onChange={e => setN(e.target.value)} /></label></div>
        {buttons("Add to the bill", !!text.trim() && Number(m.amount) > 0 && Number(n) >= 1, () => post("/extras", { name: text, price: Number(m.amount), quantity: Number(n) }, "Added to the bill"))}</div>}
      {mode === "discount" && <div className="o-form"><div className="row"><label>Amount off ({cur})<input inputMode="decimal" value={m.amount} onChange={e => setM({ ...m, amount: e.target.value })} /></label><label>Why?<input value={text} maxLength={100} onChange={e => setText(e.target.value)} /></label></div>
        {buttons("Give the discount", !!text.trim() && Number(m.amount) > 0, () => post("/discounts", { amount: Number(m.amount), reason: text }, "Discount added"))}</div>}
      {(mode === "pay" || mode === "back") && <div className="o-form"><MoneyFields cur={cur} methods={board.paymentMethods} value={m} onChange={setM} />
        {buttons(mode === "pay" ? "Save the payment" : "Give it back", Number(m.amount) > 0 && (mode === "back" || moneyReady(m)), () => post(mode === "pay" ? "/payments" : "/give-back", moneyBody(m), mode === "pay" ? "Payment saved" : "Given back"))}</div>}
      {mode === "move" && <div className="o-form"><div className="o-field">Move to<Choice of={ready.map(x => [String(x.id), `${x.name}, ${x.typeName}`] as const)} value={String(room)} onChange={v => setRoom(Number(v))} />
        <span className="hint">The price stays the same. {ready.length === 0 && "No other room is clean and empty."}</span></div>{buttons("Move them", !!room, () => post("/move", { roomId: room }, "Moved"))}</div>}
      {mode === "out" && open && <CheckOut url={url} s={s} board={board} post={post} busy={busy} onCancel={() => setMode(null)} />}

      {s.billOrderId && outletId && <div className="o-recipe-sec">
        {s.taxReady || s.invoiceNumber ? <InvoicePart key={s.billOrderId} outletId={outletId} orderId={s.billOrderId} toast={toast} /> : <p className="sub" style={{ margin: 0 }}>No tax invoice: head office must set this hotel&apos;s PAN first.</p>}
        {s.refunded > 0 && <p className="sub" style={{ margin: 0 }}>{money2(s.refunded, cur)} was given back after check-out.</p>}
        {mode === "refund" ? <div className="o-form"><MoneyFields cur={cur} methods={board.paymentMethods} value={m} onChange={setM} /><label>Why?<input value={text} maxLength={200} onChange={e => setText(e.target.value)} /></label>
          {buttons("Give it back", Number(m.amount) > 0 && !!text.trim(), () => post("/refund", { amount: Number(m.amount), method: m.method, reason: text }, "Refunded"), true)}</div>
          : manager && <div><button type="button" className="o-btn small danger" onClick={() => start("refund")}><Icon name="Undo2" size={16} />Refund</button></div>}
      </div>}
    </>
  );
}

/** The last step: what's left is paid, by one or more ways, and the tax invoice is made. */
function CheckOut({ s, board, post, busy, onCancel }: Part & { onCancel: () => void }) {
  const { outletId, manager } = useOutletScope();
  const cur = s.stay.currency, due = Math.round((s.totalToday - s.stay.paid) * 100) / 100;
  const [pays, setPays] = useState<Money[]>([{ ...NO_MONEY, amount: String(Math.max(0, due)) }]);
  const [back, setBack] = useState("Cash");
  const [khata, setKhata] = useState<number | null>(null);
  // A guest without a room isn't on the register, so a big bill has no address for its tax invoice yet.
  const big = s.stay.visit && s.taxReady && s.totalToday >= 10_000;
  const [buyer, setBuyer] = useState({ buyerName: big ? s.stay.guestName : "", buyerAddress: "", buyerTaxId: "" });
  const [company, setCompany] = useState(big);
  const credit = pays.some(p => p.method === "Credit");
  const book = useLoad<{ accounts: { id: number; name: string; available: number; active: boolean }[] }>(credit ? `/api/outlets/${outletId}/khata` : null);
  const sum = Math.round(pays.reduce((a, p) => a + Number(p.amount || 0), 0) * 100) / 100;
  const early = s.nightsToday < s.stay.nights;
  const go = () => post("/check-out", { expectedTotal: s.totalToday, payments: due > 0 ? pays.map(moneyBody) : [], creditAccountId: credit ? khata : null, giveBackMethod: due < 0 ? back : null,
    ...(company ? { ...Object.fromEntries(Object.entries(buyer).map(([k, v]) => [k, v.trim() || null])), fullInvoice: true } : {}) }, s.stay.visit ? "Bill settled" : "Checked out");
  return (
    <div className="o-recipe-sec"><h3>{s.stay.visit ? "Settle the bill" : "Check out"}: {money2(s.totalToday, cur)}</h3>
      {early && <p className="notice" style={{ margin: 0 }}>They leave {count(s.stay.nights - s.nightsToday, "night")} early and pay for {count(s.nightsToday, "night")}. If your hotel charges for leaving early, add it as an extra first.</p>}
      <div className="o-form">
        {due > 0 && pays.map((p, i) => <MoneyFields key={i} cur={cur} methods={manager ? [...board.paymentMethods, "Credit"] : board.paymentMethods} value={p} onChange={v => setPays(pays.map((x, j) => j === i ? v : x))} />)}
        {credit && <label>Whose khata?<select value={khata ?? ""} onChange={e => setKhata(Number(e.target.value) || null)}><option value="">Pick a company or agent</option>{book.data?.accounts.filter(a => a.active).map(a => <option key={a.id} value={a.id}>{a.name}, {money2(a.available, cur)} left</option>)}</select></label>}
        {due > 0 && <div><button type="button" className="o-btn small" onClick={() => setPays([...pays, { ...NO_MONEY, method: "Card", amount: String(Math.max(0, Math.round((due - sum) * 100) / 100)) }])}>Split the payment</button></div>}
        {due > 0 && sum !== due && <span className="hint">{sum < due ? `${money2(due - sum, cur)} more to pay.` : `${money2(sum - due, cur)} too much.`}</span>}
        {due < 0 && <div className="o-field">They paid {money2(-due, cur)} too much. Give it back by<Choice of={board.paymentMethods.map(x => [x, methodName(x)] as const)} value={back} onChange={setBack} /></div>}
        <div className="o-field">Tax invoice for<Choice of={[["guest", s.stay.guestName], ["company", "A company, or another name"]]} value={company ? "company" : "guest"} onChange={v => setCompany(v === "company")} /></div>
        {big && <span className="hint">A tax invoice of NPR 10,000 or more needs a name and an address.</span>}
        {company && <div className="row"><label>Name<input value={buyer.buyerName} maxLength={120} onChange={e => setBuyer({ ...buyer, buyerName: e.target.value })} /></label>
          <label>Address<input value={buyer.buyerAddress} maxLength={200} onChange={e => setBuyer({ ...buyer, buyerAddress: e.target.value })} /></label><label>PAN<input value={buyer.buyerTaxId} maxLength={15} inputMode="numeric" onChange={e => setBuyer({ ...buyer, buyerTaxId: e.target.value })} /></label></div>}
        <button type="button" className="o-btn primary big" disabled={busy || (due > 0 && (sum !== due || !pays.every(moneyReady))) || (credit && !khata)} onClick={go}>{busy ? "Saving…" : s.stay.visit ? due > 0 ? `Take ${money2(due, cur)} and close the bill` : "Close the bill" : due > 0 ? `Take ${money2(due, cur)} and check out` : "Check out"}</button>
        <button type="button" className="o-btn" onClick={onCancel}>Not yet</button>
      </div>
    </div>
  );
}
