"use client";
import { useState } from "react";
import { Pill, type useToast } from "@ng/ui/outlet-kit";

/** What the hotel pages share: the server's shapes, dates, countries, choosing how money is paid, and printing. */

export type T = ReturnType<typeof useToast>;
export type Status = "Booked" | "InHouse" | "CheckedOut" | "Cancelled" | "NoShow";
export type RoomState = "Clean" | "Dirty" | "OutOfOrder";
export type StayRow = { id: number; status: Status; guestName: string; phone: string | null; roomId: number | null; roomName: string | null; typeId: number; typeName: string; arrive: string; depart: string;
  nights: number; adults: number; children: number; source: string; meals: string; rate: number; currency: string; note: string | null; total: number; paid: number; due: number;
  /** A bill for services only, without a room. */ visit: boolean };
export type RoomType = { id: number; name: string; sleeps: number; rate: number; note: string | null; active: boolean; rooms: number };
export type Room = { id: number; name: string; typeId: number; typeName: string; floor: string | null; state: RoomState; stateNote: string | null; active: boolean; stay: StayRow | null; nextArrive: string | null };
export type Settings = { on: boolean; checkIn: string; checkOut: string; consent: boolean; only: boolean };
export type Board = { settings: Settings; supported: boolean; today: string; currency: string; types: RoomType[]; rooms: Room[]; arrivals: StayRow[]; leaving: StayRow[]; inHouse: number; guests: number; free: number;
  toClean: number; fnmisWaiting: number; paymentMethods: string[]; requests: number };
export type Vacancy = { typeId: number; name: string; sleeps: number; rate: number; free: number; roomIds: number[] };
export type Guest = { id: number; name: string; nationality: string; gender: string | null; birthDate: string | null; minor: boolean; idType: string; idNumber: string; visaNumber: string | null; visaExpires: string | null;
  address: string | null; temporaryAddress: string | null; phone: string | null; comingFrom: string | null; goingTo: string | null; purpose: string | null; guardianName: string | null; guardianRelation: string | null;
  guardianPhone: string | null; guardianAgreed: boolean; fnmisAt: string | null; erased: boolean };
export type Visitor = { id: number; name: string; phone: string; idType: string; idNumber: string; arrivedAt: string; leftAt: string | null };
export type Line = { id: number | null; kind: string; text: string; quantity: number; amount: number; at: string | null; method: string | null; reference: string | null; by: string | null; orderId: number | null; voided: boolean };
export type Stay = { stay: StayRow; email: string | null; sourceRef: string | null; checkedInAt: string | null; checkedOutAt: string | null; consentAt: string | null; cancelReason: string | null; guests: Guest[]; visitors: Visitor[];
  missing: string[]; lines: Line[]; nightsToday: number; totalToday: number; tax: number; billOrderId: number | null; billNumber: number | null; invoiceNumber: string | null; refunded: number; taxReady: boolean; text: string };

export const STATUS: Record<Status, { tone: "ok" | "warn" | "bad" | "info" | "mute"; label: string }> = {
  Booked: { tone: "info", label: "Booked" }, InHouse: { tone: "ok", label: "Staying" }, CheckedOut: { tone: "mute", label: "Left" }, Cancelled: { tone: "bad", label: "Cancelled" }, NoShow: { tone: "bad", label: "Didn't come" },
};
export const StatusPill = ({ s }: { s: Status }) => <Pill tone={STATUS[s].tone}>{STATUS[s].label}</Pill>;
export const SOURCES = ["Walk-in", "Phone", "Website", "Travel agent", "Company", "Booking.com", "Agoda", "Expedia", "Airbnb", "Other"];
export const MEALS: Record<string, string> = { None: "Room only", Breakfast: "Breakfast", HalfBoard: "Breakfast and dinner", FullBoard: "All meals" };
export const ID_TYPES = ["Citizenship", "National ID", "Passport", "Driving licence", "Voter ID", "Aadhaar", "Birth certificate", "Other government ID"];

/** A plain date (2026-12-22) as people say it. Never through the browser's time zone, which could shift it by a day. */
export const day = (d: string, long = false) => new Date(`${d}T00:00:00Z`).toLocaleDateString("en-IN", { timeZone: "UTC", weekday: long ? "short" : undefined, day: "numeric", month: "short" });
export const addDays = (d: string, n: number) => new Date(Date.parse(`${d}T00:00:00Z`) + n * 86_400_000).toISOString().slice(0, 10);
export const nightsBetween = (a: string, b: string) => Math.round((Date.parse(b) - Date.parse(a)) / 86_400_000);
export const count = (n: number, one: string, many = `${one}s`) => `${n} ${n === 1 ? one : many}`;
export const people = (s: { adults: number; children: number }) => `${count(s.adults, "adult")}${s.children ? `, ${count(s.children, "child", "children")}` : ""}`;

const CODES = "NP IN CN BD BT LK PK US GB AU DE FR JP KR AE AF AL AM AR AT AZ BA BE BG BH BO BR BY CA CH CL CO CR CU CY CZ DK DZ EC EE EG ES ET FI GE GH GR GT HK HN HR HU ID IE IL IQ IR IS IT JM JO KE KG KH KW KZ LA LB LT LU LV LY MA MD ME MK MM MN MO MT MU MV MX MY NG NL NO NZ OM PA PE PH PL PS PT PY QA RO RS RU RW SA SD SE SG SI SK SN SY TH TJ TL TM TN TR TW TZ UA UG UY UZ VE VN YE ZA ZM ZW".split(" ");
const names = new Intl.DisplayNames(["en"], { type: "region" });
export const country = (code: string) => { try { return names.of(code) ?? code; } catch { return code; } };
/** Nepal, its neighbours and the most common visitors first, then everyone else by name. */
export const COUNTRIES = [...CODES.slice(0, 14), ...CODES.slice(14).sort((a, b) => country(a).localeCompare(country(b)))].map(c => ({ code: c, name: country(c) }));

export const methodName = (m: string) => m === "QR" ? "Our QR" : m === "Credit" ? "Khata" : m;

export type Money = { amount: string; method: string; reference: string };
export const NO_MONEY: Money = { amount: "", method: "Cash", reference: "" };
export const moneyBody = (m: Money) => ({ amount: Number(m.amount), method: m.method, reference: m.reference.trim() || null });
export const moneyReady = (m: Money) => Number(m.amount) > 0 && (m.method !== "QR" || m.reference.trim().length >= 4);

/** How much, and how it was paid. */
export function MoneyFields({ cur, methods, value, onChange, label = "Amount" }: { cur: string; methods: string[]; value: Money; onChange: (m: Money) => void; label?: string }) {
  return (
    <>
      <div className="o-field">Paid by<div className="o-choice">{methods.map(m => <button key={m} type="button" aria-pressed={value.method === m} onClick={() => onChange({ ...value, method: m, reference: "" })}>{methodName(m)}</button>)}</div></div>
      <div className="row">
        <label>{label} ({cur})<input inputMode="decimal" value={value.amount} onChange={e => onChange({ ...value, amount: e.target.value })} /></label>
        {value.method !== "Cash" && value.method !== "Credit" && <label>Transaction number{value.method === "QR" ? "" : " (optional)"}<input value={value.reference} maxLength={40} autoComplete="off" onChange={e => onChange({ ...value, reference: e.target.value })} /></label>}
      </div>
    </>
  );
}

export const Choice = ({ of, value, onChange }: { of: readonly (readonly [string, string])[]; value: string; onChange: (v: string) => void }) =>
  <div className="o-choice">{of.map(([v, label]) => <button key={v} type="button" aria-pressed={value === v} onClick={() => onChange(v)}>{label}</button>)}</div>;

/** Remembers whether something is being saved, so a button can't be pressed twice. */
export function useSaving(toast: T) {
  const [busy, setBusy] = useState(false);
  const run = async (work: () => Promise<unknown>) => { setBusy(true); try { await work(); return true; } catch (e) { toast.fail(e); return false; } finally { setBusy(false); } };
  return { busy, run };
}

const esc = (s: string | null | undefined) => (s ?? "").replace(/[<>&"]/g, c => ({ "<": "&lt;", ">": "&gt;", "&": "&amp;", '"': "&quot;" })[c]!);

export function printText(title: string, text: string) {
  const w = window.open("", "_blank", "width=420,height=720");
  if (!w) return false;
  w.document.write(`<title>${esc(title)}</title><pre style="font:13px/1.35 monospace;margin:16px">${esc(text)}</pre>`);
  w.document.close(); w.focus(); w.print();
  return true;
}

/** The paper the guests sign: their details, the hotel's times and, for adults sharing a room, their consent. */
export function printCard(s: Stay, hotel: { name: string; address: string }, set: Settings) {
  const w = window.open("", "_blank", "width=820,height=900");
  if (!w) return false;
  const adults = s.guests.filter(g => !g.minor);
  const field = (label: string, value: string | null | undefined) => `<div><small>${esc(label)}</small><b>${esc(value) || "&nbsp;"}</b></div>`;
  w.document.write(`<title>Registration card</title><style>
    body{font:14px/1.4 system-ui,sans-serif;margin:28px;color:#111}h1{font-size:20px;margin:0}h2{font-size:15px;margin:18px 0 6px}.g{display:grid;grid-template-columns:repeat(3,1fr);gap:8px 16px;border:1px solid #999;border-radius:6px;padding:10px;margin-bottom:8px;break-inside:avoid}
    small{display:block;color:#555;font-size:11px}b{display:block;border-bottom:1px dotted #aaa;min-height:20px}.s{display:grid;grid-template-columns:1fr 1fr;gap:34px 24px;margin-top:36px}.s div{border-top:1px solid #111;padding-top:4px}p{margin:6px 0}</style>
    <h1>${esc(hotel.name)}</h1><p>${esc(hotel.address)}</p><h2>Guest registration card</h2>
    <div class="g">${field("Room", s.stay.roomName)}${field("Arrives", `${s.stay.arrive}, from ${set.checkIn}`)}${field("Leaves", `${s.stay.depart}, by ${set.checkOut}`)}${field("Guests", people(s.stay))}${field("Price for a night, VAT included", `${s.stay.currency} ${s.stay.rate}`)}${field("Meals", MEALS[s.stay.meals])}</div>
    ${s.guests.map(g => `<div class="g">${field("Name", g.name)}${field("Nationality", country(g.nationality))}${field("Date of birth", g.birthDate)}${field(g.idType, g.idNumber)}${field("Phone", g.phone)}${field("Permanent address", g.address)}${field("Temporary address", g.temporaryAddress)}${field("Coming from", g.comingFrom)}${field("Going to", g.goingTo)}${g.minor ? field("Parent or guardian", [g.guardianName, g.guardianRelation, g.guardianPhone].filter(Boolean).join(", ")) : ""}</div>`).join("")}
    ${set.consent && adults.length > 1 ? `<h2>Consent</h2><p>Each of us is 18 or older and shares this room of our own free will.</p><p>हामी सबै १८ वर्ष पुगेका छौं र आफ्नै स्वेच्छाले यो कोठामा सँगै बस्न सहमत छौं।</p>` : ""}
    <p><small>The hotel records these details because the law asks hotels to. They are shown to the authorities only when the law requires it.</small></p>
    <div class="s">${(adults.length ? adults : s.guests).map(g => `<div>${esc(g.name)}, signature and date</div>`).join("")}<div>For the hotel</div></div>`);
  w.document.close(); w.focus(); w.print();
  return true;
}
