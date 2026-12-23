"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Loading, money, Sheet, useLoad } from "@ng/ui/outlet-kit";
import { addDays, Choice, count, MEALS, MoneyFields, moneyBody, moneyReady, nightsBetween, NO_MONEY, SOURCES, useSaving, type Board, type Stay, type T, type Vacancy } from "./kit";

/** A new booking or walk-in, or a change to one. Only room types that are free for the dates can be picked. */
export function BookingSheet({ url, board, stay, start, onClose, onDone, toast }: { url: string; board: Board; stay?: Stay; start?: { roomId?: number; typeId?: number; arrive?: string }; onClose: () => void; onDone: (s: Stay) => void; toast: T }) {
  const was = stay?.stay;
  const inHouse = was?.status === "InHouse";
  const cur = board.currency;
  const [f, setF] = useState({
    arrive: was?.arrive ?? start?.arrive ?? board.today, depart: was?.depart ?? addDays(start?.arrive ?? board.today, 1), adults: String(was?.adults ?? 1), children: String(was?.children ?? 0),
    typeId: was?.typeId ?? start?.typeId ?? 0, roomId: was?.roomId ?? start?.roomId ?? null, guestName: was?.guestName ?? "", phone: was?.phone ?? "", email: stay?.email ?? "", source: was?.source ?? "Walk-in", sourceRef: stay?.sourceRef ?? "",
    meals: was?.meals ?? "None", rate: was ? String(was.rate) : "", note: was?.note ?? "",
  });
  const [paid, setPaid] = useState(NO_MONEY);
  const [advance, setAdvance] = useState(false);
  const { busy, run } = useSaving(toast);
  const nights = f.arrive && f.depart ? nightsBetween(f.arrive, f.depart) : 0;
  const free = useLoad<Vacancy[]>(nights > 0 ? `${url}/free?from=${f.arrive}&to=${f.depart}${was ? `&stayId=${was.id}` : ""}` : null);
  const type = board.types.find(t => t.id === f.typeId);
  const rate = f.rate === "" ? type?.rate ?? 0 : Number(f.rate);
  const guests = Number(f.adults) + Number(f.children);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const save = () => run(async () => {
    const body = { ...f, adults: Number(f.adults), children: Number(f.children), rate: f.rate === "" ? null : Number(f.rate), phone: f.phone || null, email: f.email || null, sourceRef: f.sourceRef || null, note: f.note || null,
      advance: !was && advance ? moneyBody(paid) : null };
    onDone(await call<Stay>(was ? `${url}/stays/${was.id}` : `${url}/stays`, { method: was ? "PUT" : "POST", body: JSON.stringify(body) }));
  });

  return (
    <Sheet title={was ? "Change the booking" : "Book a room"} onClose={onClose} wide>
      <div className="o-form">
        <div className="row">
          {!inHouse && <label>First night<input type="date" value={f.arrive} min={was ? undefined : board.today} onChange={e => { const a = e.target.value; set({ arrive: a, depart: a && f.depart <= a ? addDays(a, Math.max(1, nights)) : f.depart }); }} /></label>}
          <label>Leaves on<input type="date" value={f.depart} min={addDays(f.arrive || board.today, 1)} onChange={e => set({ depart: e.target.value })} /></label>
          <label>Adults<input type="number" inputMode="numeric" min={0} max={20} value={f.adults} onChange={e => set({ adults: e.target.value })} /></label>
          <label>Under 18<input type="number" inputMode="numeric" min={0} max={20} value={f.children} onChange={e => set({ children: e.target.value })} /></label>
        </div>
        {!inHouse && <div className="o-field">Room type
          {!free.data ? nights < 1 ? <span className="hint">Pick a leaving day after the first night.</span> : <Loading what="Checking what is free" /> : (
            <div className="o-choice pay-khata">{free.data.map(v => (
              <button key={v.typeId} type="button" disabled={v.free < 1 && v.typeId !== was?.typeId} aria-pressed={f.typeId === v.typeId} onClick={() => set({ typeId: v.typeId, roomId: null, rate: was?.typeId === v.typeId ? String(was.rate) : "" })}>
                <b>{v.name}</b><small>{money(v.rate, cur)} a night, sleeps {v.sleeps}, {v.free < 1 ? "full" : `${v.free} free`}</small></button>))}</div>)}
          {type && guests > type.sleeps && <span className="hint">{type.name} sleeps {type.sleeps}. Add an extra bed on the bill, or book a second room.</span>}
        </div>}
        <div className="row">
          <label>Guest&apos;s name<input value={f.guestName} maxLength={80} onChange={e => set({ guestName: e.target.value })} /></label>
          <label>Phone<input inputMode="tel" value={f.phone} maxLength={20} onChange={e => set({ phone: e.target.value })} placeholder="98XXXXXXXX" /></label>
        </div>
        <div className="o-field">Meals in the price<Choice of={Object.entries(MEALS)} value={f.meals} onChange={meals => set({ meals })} /></div>
        <div className="row">
          <label>Came through<select value={f.source} onChange={e => set({ source: e.target.value })}>{SOURCES.map(s => <option key={s}>{s}</option>)}</select></label>
          {f.source !== "Walk-in" && f.source !== "Phone" && <label>Their booking number<input value={f.sourceRef} maxLength={40} onChange={e => set({ sourceRef: e.target.value })} /></label>}
          <label>Price for a night ({cur}, VAT included)<input inputMode="decimal" value={f.rate} onChange={e => set({ rate: e.target.value })} placeholder={type ? String(type.rate) : ""} /></label>
        </div>
        <label>Note (optional)<input value={f.note} maxLength={300} onChange={e => set({ note: e.target.value })} placeholder="Late arrival, ground floor please" /></label>
        {!was && <>
          <div className="o-field">Paid in advance?<Choice of={[["no", "Nothing yet"], ["yes", "Yes, some of it"]]} value={advance ? "yes" : "no"} onChange={v => setAdvance(v === "yes")} /></div>
          {advance && <MoneyFields cur={cur} methods={board.paymentMethods} value={paid} onChange={setPaid} />}
        </>}
        <button type="button" className="o-btn primary big" disabled={busy || nights < 1 || !f.typeId || !f.guestName.trim() || guests < 1 || (advance && !moneyReady(paid))} onClick={save}>
          {busy ? "Saving…" : was ? "Save the booking" : `Book ${count(Math.max(1, nights), "night")}${type ? `: ${money(rate * nights, cur)}` : ""}`}</button>
      </div>
    </Sheet>
  );
}
