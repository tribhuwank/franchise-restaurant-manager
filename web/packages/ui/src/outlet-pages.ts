import type { FrameGroup } from "./frame";

/** The outlet manager's site, grouped the way a shift runs. Nothing from head office. */
export const OUTLET_GROUPS: FrameGroup[] = [
  { key: "today", title: "Today", icon: "LayoutDashboard", pages: [
    { href: "/outlet", label: "Home", icon: "LayoutDashboard", keywords: "dashboard sales overview" },
    { href: "/outlet/daily", label: "Daily routine", icon: "ListChecks", keywords: "opening closing checklist day close" },
    { href: "/outlet/notices", label: "Notices", icon: "Megaphone", keywords: "head office messages" },
    { href: "/outlet/assistant", label: "Assistant", icon: "Sparkles", keywords: "ai ask question write draft reply" },
  ] },
  { key: "selling", title: "Selling", icon: "ShoppingBag", pages: [
    { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart", keywords: "pos till new order sell" },
    { href: "/outlet/crm", label: "Guests & floor", icon: "Sparkles", keywords: "front of house crm guests floor allergies waitlist concierge vip" },
    { href: "/outlet/pos", label: "Bills & cash", icon: "Receipt", keywords: "pos bills refunds voids till drawer cash up" },
    { href: "/outlet/khata", label: "Khata (credit)", icon: "NotebookPen", keywords: "khata udhaar credit owed regulars office limit repayment" },
    { href: "/outlet/tables", label: "Tables & bookings", icon: "Armchair", keywords: "floor reservations waitlist qr" },
    { href: "/outlet/deliveries", label: "Deliveries", icon: "Bike", keywords: "riders online orders delivery" },
  ] },
  { key: "hotel", title: "Hotel", icon: "BedDouble", pages: [
    { href: "/outlet/hotel", label: "Front desk", icon: "BedDouble", keywords: "hotel rooms booking reservation check in check out guest calendar housekeeping" },
    { href: "/outlet/services", label: "Trips, events & services", icon: "CalendarCheck", keywords: "hotel booking trip tour trek event hall wedding meeting spa massage airport pickup transfer online requests" },
    { href: "/outlet/guest-register", label: "Guest register", icon: "ScrollText", keywords: "hotel police fnmis passport citizenship foreign immigration identity" },
    { href: "/outlet/rooms", label: "Rooms & prices", icon: "Tag", keywords: "hotel room types rate occupancy setup" },
  ] },
  { key: "kitchen", title: "Kitchen", icon: "ChefHat", pages: [
    { href: "/outlet/kitchen", label: "Kitchen & stock", icon: "ChefHat", keywords: "tickets stock waste equipment purchase" },
    { href: "/outlet/menu", label: "Menu & recipes", icon: "BookOpen", keywords: "dishes recipe ingredients cost" },
    { href: "/outlet/menu-profit", label: "Menu profit", icon: "TrendingUp", keywords: "menu engineering margin stars plowhorse puzzle dog plate cost" },
    { href: "/outlet/buying", label: "Buying & suppliers", icon: "Truck", keywords: "purchase orders vendor invoice grn three way match sla price rise" },
    { href: "/outlet/food-safety", label: "Food safety", icon: "Thermometer", keywords: "haccp temperature fridge freezer cold chain sensor log hot holding" },
    { href: "/outlet/maintenance", label: "Maintenance", icon: "Wrench", keywords: "equipment repair service breakdown qr sticker asset preventive" },
  ] },
  { key: "people", title: "People", icon: "Users", pages: [
    { href: "/outlet/staff", label: "Staff", icon: "Users", keywords: "team rota attendance sign-ins" },
    { href: "/outlet/shifts", label: "Shifts & labour", icon: "Repeat", keywords: "shift swap labour forecast rota cost staffing" },
    { href: "/outlet/payroll", label: "Payroll", icon: "HandCoins", keywords: "pay salary" },
    { href: "/outlet/customers", label: "Customers", icon: "Star", keywords: "loyalty points wallet complaints ratings" },
  ] },
  { key: "money", title: "Money", icon: "Wallet", pages: [
    { href: "/outlet/day-close", label: "Day close (Z-report)", icon: "Receipt", keywords: "z report end of day tax vat gst commission petty cash" },
    { href: "/outlet/tax-books", label: "Tax books", icon: "FileText", keywords: "vat sales book return register ird cbms invoice accountant miti" },
    { href: "/outlet/prime-cost", label: "Prime cost", icon: "BarChart3", keywords: "food labour cost percentage benchmark" },
    { href: "/outlet/accounts", label: "Accounts", icon: "Landmark", keywords: "profit loss expenses tax books" },
  ] },
];
const BAR = [
  { href: "/outlet", label: "Home", icon: "LayoutDashboard" },
  { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart" },
  { href: "/outlet/pos", label: "Bills", icon: "Receipt" },
  { href: "/outlet/kitchen", label: "Kitchen", icon: "ChefHat" },
];
const HOTEL_BAR = [
  { href: "/outlet/hotel", label: "Front desk", icon: "BedDouble" },
  { href: "/outlet/services", label: "Services", icon: "CalendarCheck" },
  { href: "/outlet/guest-register", label: "Guests", icon: "ScrollText" },
  { href: "/outlet/pos", label: "Bills", icon: "Receipt" },
];

/** What the front desk opens. The server refuses them everything else. */
const DESK = ["/outlet/hotel", "/outlet/services", "/outlet/guest-register"];
/** What a hotel without a restaurant has no use for. Bills, khata, staff and the books stay. */
const RESTAURANT = ["/outlet", "/outlet/daily", "/outlet/assistant", "/outlet/till", "/outlet/crm", "/outlet/tables", "/outlet/deliveries", "/outlet/kitchen", "/outlet/menu", "/outlet/menu-profit",
  "/outlet/buying", "/outlet/food-safety", "/outlet/customers", "/outlet/prime-cost"];

/** @property desk The person works the front desk. @property hotel The outlet has rooms. @property only It has rooms and no restaurant. */
export type OutletSite = { desk: boolean; hotel: boolean; only: boolean };

/** The menu for one person at one outlet. */
export function outletGroups({ desk, hotel, only }: OutletSite): FrameGroup[] {
  const shows = (g: FrameGroup, href: string) => desk ? DESK.includes(href) : only ? !RESTAURANT.includes(href) : g.key !== "hotel" || hotel;
  const groups = OUTLET_GROUPS.map(g => ({ ...g, pages: g.pages.filter(p => shows(g, p.href)) })).filter(g => g.pages.length > 0);
  if (!only || desk) return groups;
  // The rooms come first, and what's left of the others gets a name that fits.
  const names: Record<string, { title: string; icon: string }> = { selling: { title: "Bills", icon: "Receipt" }, kitchen: { title: "Upkeep", icon: "Wrench" } };
  return groups.map(g => ({ ...g, ...names[g.key] })).sort((a, b) => Number(b.key === "hotel") - Number(a.key === "hotel"));
}

/** Up to four pages for the bar at the bottom of a phone. */
export const outletBar = ({ desk, only }: OutletSite) => desk ? HOTEL_BAR.filter(b => DESK.includes(b.href)) : only ? HOTEL_BAR : BAR;

/** Where signing in lands. */
export const firstPage = (site: OutletSite) => outletGroups(site)[0].pages[0].href;
