import type { FrameGroup, FramePage } from "./frame";
import { outletGroups } from "./outlet-pages.ts";

/** The hotel's own site. The front desk, the manager and a cashier sign in here; a cashier has the front desk's pages. */
export const HOTEL_ROLES = ["Manager", "Cashier", "FrontDesk"];

const DESK: FramePage[] = [
  { href: "/hotel-desk", label: "Today", icon: "LayoutDashboard", keywords: "dashboard home arriving leaving overview" },
  { href: "/hotel-desk/front-desk", label: "Front desk", icon: "BedDouble", keywords: "rooms booking reservation check in check out calendar housekeeping" },
  { href: "/hotel-desk/services", label: "Trips, events & services", icon: "CalendarCheck", keywords: "booking trip tour trek event hall wedding meeting spa massage airport pickup transfer online website requests" },
  { href: "/hotel-desk/guest-register", label: "Guest register", icon: "ScrollText", keywords: "police fnmis passport citizenship foreign immigration identity" },
];
const ROOMS: FramePage = { href: "/hotel-desk/rooms", label: "Rooms & prices", icon: "Tag", keywords: "room types rate setup settings switch" };

/** The menu for one person. @param only The outlet has rooms and no restaurant: then its bills, staff and books are listed here, because there is no other day-to-day site to look for them on. */
export function hotelGroups(role: string, only: boolean, off?: readonly string[] | null): FrameGroup[] {
  const manager = role === "Manager";
  const hotel: FrameGroup = { key: "hotel", title: "Hotel", icon: "BedDouble", pages: manager ? [...DESK, ROOMS] : DESK };
  if (role === "FrontDesk") return [hotel];
  if (only) return [hotel, ...outletGroups({ role, hotel: true, only, off }).map(g => ({ ...g, pages: g.pages.filter(p => p.href.startsWith("/outlet")) })).filter(g => g.pages.length > 0)];
  return [hotel, { key: "outlet", title: "Restaurant", icon: "Store", pages: [{ href: "/outlet", label: "Restaurant site", icon: "Store", keywords: "outlet orders kitchen bills staff" }] }];
}

/** The four pages on the bar at the bottom of a phone. */
export const HOTEL_BAR = [
  { href: "/hotel-desk", label: "Today", icon: "LayoutDashboard" },
  { href: "/hotel-desk/front-desk", label: "Front desk", icon: "BedDouble" },
  { href: "/hotel-desk/services", label: "Services", icon: "CalendarCheck" },
  { href: "/hotel-desk/guest-register", label: "Guests", icon: "ScrollText" },
];
