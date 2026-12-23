import { money, Pill } from "@ng/ui/outlet-kit";

/** What the pages for trips, events and services share. */

export type Kind = "Trip" | "Trek" | "Event" | "Transfer" | "Wellness" | "Other";
export type Per = "Person" | "Booking" | "Hour";
export type Service = { id: number; kind: Kind; name: string; description: string | null; price: number; per: Per; capacity: number | null; exclusive: boolean; minutes: number; times: string[]; noticeHours: number;
  online: boolean; active: boolean; partner: string | null; licenceNo: string | null };
export type BookingStatus = "Requested" | "Confirmed" | "Done" | "Declined" | "Cancelled" | "NoShow";
export type Row = { id: number; status: BookingStatus; serviceId: number | null; kind: Kind | null; what: string; date: string; time: string; endDate: string; endTime: string; nights: number | null; name: string; phone: string | null;
  email: string | null; people: number; children: number; hours: number | null; unitPrice: number; amount: number; currency: string; note: string | null; reason: string | null; web: boolean; createdAt: string;
  stayId: number | null; bill: string | null; billOpen: boolean; due: number | null; partner: string | null; licenceNo: string | null; link: string };
export type Diary = { today: string; from: string; days: number; currency: string; online: boolean; requests: Row[]; bookings: Row[]; services: Service[] };
export type Online = { on: boolean; terms: string | null; missing: string[]; link: string };

export const KINDS: [Kind, string, string][] = [["Trip", "Trip or tour", "MapPin"], ["Trek", "Trek", "MapPin"], ["Event", "Hall or event", "PartyPopper"], ["Transfer", "Pickup or car", "Car"], ["Wellness", "Spa or wellness", "Flower2"], ["Other", "Something else", "Sparkles"]];
export const kindIcon = (k: Kind | null) => KINDS.find(x => x[0] === k)?.[2] ?? "BedDouble";
export const PER: Record<Per, string> = { Person: "a person", Booking: "a booking", Hour: "an hour" };
export const priceText = (s: { price: number; per: Per }, cur: string) => s.price === 0 ? "Free" : `${money(s.price, cur)} ${PER[s.per]}`;
export const quantity = (per: Per, people: number, hours: number) => per === "Person" ? people : per === "Hour" ? hours : 1;
export const lasts = (m: number) => m % 1440 === 0 ? `${m / 1440} ${m === 1440 ? "day" : "days"}` : m % 60 === 0 ? `${m / 60} ${m === 60 ? "hour" : "hours"}` : `${m} minutes`;

const STATUS: Record<BookingStatus, { tone: "ok" | "warn" | "bad" | "info" | "mute"; label: string }> = {
  Requested: { tone: "warn", label: "Waiting" }, Confirmed: { tone: "info", label: "Booked" }, Done: { tone: "ok", label: "Done" }, Declined: { tone: "mute", label: "Declined" },
  Cancelled: { tone: "bad", label: "Cancelled" }, NoShow: { tone: "bad", label: "Didn't come" },
};
export const BookingPill = ({ s }: { s: BookingStatus }) => <Pill tone={STATUS[s].tone}>{STATUS[s].label}</Pill>;
