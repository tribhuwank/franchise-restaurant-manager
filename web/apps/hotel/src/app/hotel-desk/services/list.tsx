import { Icon } from "@ng/ui/icon";
import { money } from "@ng/ui/outlet-kit";
import { count, day } from "../front-desk/kit";
import { BookingPill, kindIcon, type Row } from "./kit";

/** Bookings one under the other. @param dated Say the day too, when the list isn't of one day. */
export function List({ rows, onOpen, dated }: { rows: Row[]; onOpen: (r: Row) => void; dated?: boolean }) {
  const time = (r: Row) => r.nights ? `${day(r.date)}, ${count(r.nights, "night")}` : `${dated || r.date !== r.endDate ? `${day(r.date)}, ` : ""}${r.time}${r.date === r.endDate ? ` to ${r.endTime}` : `, until ${day(r.endDate)}`}`;
  return <div className="o-list">{rows.map(r => (
    <button key={r.id} type="button" className="o-item hotel-row" onClick={() => onOpen(r)} style={["Cancelled", "NoShow", "Declined"].includes(r.status) ? { opacity: .6 } : undefined}>
      <span className="o-avatar"><Icon name={kindIcon(r.kind)} size={18} /></span>
      <div><b>{r.what}</b><small>{time(r)} · {count(r.people + r.children, "person", "people")}</small><small>{r.name}{r.bill && r.bill !== "Own bill" ? ` · on ${r.bill}` : ""}</small></div>
      <div style={{ flex: "none", textAlign: "right" }}><b>{r.amount === 0 ? "Free" : money(r.amount, r.currency)}</b><BookingPill s={r.status} /></div>
    </button>))}</div>;
}
