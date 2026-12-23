"use client";
import SiteLink from "./site-link";
import { useState } from "react";
import { API_URL } from "./api";
import { Icon } from "./icon";
import { money, useLoad } from "./outlet-kit";

export type Pay = { method: "Cash" | "Card" | "QR" | "Credit" | "Room"; reference: string; creditAccountId: number | null; stayId: number | null };
export const CASH: Pay = { method: "Cash", reference: "", creditAccountId: null, stayId: null };
type PayQr = { url: string | null; name: string | null };
type InHouse = { stayId: number; room: string; guestName: string; meals: string; due: number };
const MEALS: Record<string, string> = { Breakfast: "breakfast is in the price", HalfBoard: "breakfast and dinner are in the price", FullBoard: "all meals are in the price" };
type Khata = { id: number; name: string; phone: string; balance: number; limit: number; available: number; active: boolean };

const WAYS = [["Cash", "Cash", "Banknote"], ["Card", "Card", "CreditCard"], ["QR", "Our QR", "QrCode"], ["Credit", "Khata", "NotebookPen"], ["Room", "Hotel room", "BedDouble"]] as const;

/** The server's names for what was chosen. */
export const payBody = (p: Pay) => ({ paymentMethod: p.method, paymentReference: p.method === "QR" ? p.reference.trim() : null, creditAccountId: p.method === "Credit" ? p.creditAccountId : null, stayId: p.method === "Room" ? p.stayId : null });
/** False while something the server needs is still missing. */
export const payReady = (p: Pay) => p.method === "QR" ? p.reference.trim().length >= 4 : p.method === "Credit" ? p.creditAccountId !== null : p.method === "Room" ? p.stayId !== null : true;
export const payWords = (p: Pay) => p.method === "Credit" ? "Put it on the khata" : p.method === "Room" ? "Put it on the room" : p.method === "QR" ? "Paid to our QR" : `Paid by ${p.method.toLowerCase()}`;

/** How a bill is paid at the counter: cash, card, the outlet's own payment QR, a regular customer's khata (credit), or a hotel guest's room. */
export function PayMethod({ outletId, total, cur, value, onChange }: { outletId: number; total: number; cur: string; value: Pay; onChange: (p: Pay) => void }) {
  const qr = useLoad<PayQr>(value.method === "QR" ? `/api/outlets/${outletId}/pay-qr` : null);
  const khata = useLoad<{ accounts: Khata[] }>(value.method === "Credit" ? `/api/outlets/${outletId}/khata` : null);
  const hotel = useLoad<{ on: boolean }>(`/api/outlets/${outletId}/hotel/settings`);
  const rooms = useLoad<InHouse[]>(value.method === "Room" ? `/api/outlets/${outletId}/hotel/in-house` : null);
  const [find, setFind] = useState("");
  const words = find.trim().toLowerCase();
  const open = (khata.data?.accounts ?? []).filter(a => a.active);
  const shown = open.filter(a => !words || a.name.toLowerCase().includes(words) || a.phone.includes(words)).slice(0, 6);
  return (
    <div className="o-field">Paid by
      <div className="o-choice">
        {WAYS.filter(([m]) => m !== "Room" || hotel.data?.on).map(([m, label, icon]) => <button key={m} type="button" aria-pressed={value.method === m} onClick={() => onChange({ ...CASH, method: m })}><Icon name={icon} size={16} /> {label}</button>)}
      </div>
      {value.method === "QR" && (!qr.data ? qr.error && <span className="hint">{qr.error}</span> : !qr.data.url
        ? <span className="hint">No payment QR yet. Add the picture of your bank or wallet QR under <SiteLink href="/outlet/pos">Bills &amp; cash</SiteLink>, Settings.</span>
        : <div className="pay-qr">
            {/* eslint-disable-next-line @next/next/no-img-element */}
            <img src={API_URL + qr.data.url} alt="The outlet's payment QR" />
            <div className="o-form">
              <span className="hint">Ask the customer to scan it and pay <b>{money(total, cur)}</b>{qr.data.name ? <> to <b>{qr.data.name}</b></> : null}. Check your bank or wallet app shows the money before you go on.</span>
              <label>Transaction number<input value={value.reference} maxLength={40} autoComplete="off" onChange={e => onChange({ ...value, reference: e.target.value })} placeholder="From the payment message" /></label>
            </div>
          </div>)}
      {value.method === "Credit" && (!khata.data ? khata.error && <span className="hint">{khata.error}</span> : open.length === 0
        ? <span className="hint">Nobody has a khata yet. Open one on the <SiteLink href="/outlet/khata">Khata</SiteLink> page.</span>
        : <div className="o-form">
            {open.length > 6 && <input value={find} onChange={e => setFind(e.target.value)} placeholder="Name or phone" aria-label="Find a khata" />}
            <div className="o-choice pay-khata">
              {shown.map(a => { const short = a.available < total; return (
                <button key={a.id} type="button" disabled={short} aria-pressed={value.creditAccountId === a.id} onClick={() => onChange({ ...value, creditAccountId: a.id })}>
                  <b>{a.name}</b><small>Owes {money(a.balance, cur)}, {short ? `only ${money(Math.max(0, a.available), cur)} left of the limit` : `${money(a.available, cur)} left`}</small></button>); })}
              {shown.length === 0 && <span className="hint">No khata matches.</span>}
            </div>
          </div>)}
      {value.method === "Room" && (!rooms.data ? rooms.error && <span className="hint">{rooms.error}</span> : rooms.data.length === 0
        ? <span className="hint">No guests are checked in. Check them in on the <SiteLink href="/hotel-desk/front-desk">Front desk</SiteLink> page.</span>
        : <div className="o-form">
            <div className="o-choice pay-khata">{rooms.data.map(r => (
              <button key={r.stayId} type="button" aria-pressed={value.stayId === r.stayId} onClick={() => onChange({ ...value, stayId: r.stayId })}><b>{r.room}: {r.guestName}</b><small>{MEALS[r.meals] ? `Careful: ${MEALS[r.meals]}` : "Room only"}</small></button>))}</div>
            <span className="hint">The guest signs the receipt and pays at check-out.</span>
          </div>)}
    </div>
  );
}
