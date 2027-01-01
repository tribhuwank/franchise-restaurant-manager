import type { FrameGroup, FramePage } from "./frame";
import { without } from "./part-pages.ts";

/** The hotel has a site of its own (hotel-pages.ts). The outlet site only leads there. */
export const HOTEL_DESK: FramePage = { href: "/hotel-desk", label: "Hotel desk", icon: "BedDouble", keywords: "hotel rooms booking front desk check in trips events services guest register" };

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
  { key: "hotel", title: "Hotel", icon: "BedDouble", pages: [HOTEL_DESK] },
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
  { href: "/hotel-desk", label: "Hotel", icon: "BedDouble" },
  { href: "/outlet/pos", label: "Bills", icon: "Receipt" },
  { href: "/outlet/khata", label: "Khata", icon: "NotebookPen" },
  { href: "/outlet/staff", label: "Staff", icon: "Users" },
];

/** The jobs people sign in for at an outlet, besides the manager. Each has a dashboard of its own; the server refuses them everything else. */
export type Job = "TableManager" | "Cook" | "Cashier" | "Rider" | "FrontDesk";
export type OutletRole = "Manager" | Job;
type Work = { label: string; icon: string; does: string; pages: FramePage[] };

const DAILY: FramePage = { href: "/outlet/daily", label: "Checklists", icon: "ListChecks", keywords: "opening closing routine" };

export const JOBS: Record<Job, Work> = {
  TableManager: { label: "Table manager", icon: "Armchair", does: "Seats guests, takes their orders and serves them. Takes no payments.", pages: [
    { href: "/outlet/floor", label: "My tables", icon: "Armchair", keywords: "floor ready serve calls dashboard" },
    { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart", keywords: "menu dishes round" },
    { href: "/outlet/tables", label: "Bookings", icon: "CalendarDays", keywords: "reservations waitlist walk in" },
  ] },
  Cook: { label: "Cook", icon: "ChefHat", does: "Cooks the tickets, preps, logs waste and switches dishes off when they run out.", pages: [
    { href: "/outlet/kitchen", label: "Kitchen", icon: "ChefHat", keywords: "tickets prep stock waste equipment menu dashboard" },
    { href: "/outlet/food-safety", label: "Food safety", icon: "Thermometer", keywords: "temperature fridge freezer log" },
    DAILY,
  ] },
  Cashier: { label: "Cashier", icon: "Receipt", does: "Sells at the counter, takes table payments, runs the cash drawer and hands orders to riders.", pages: [
    { href: "/outlet/counter", label: "Counter", icon: "Store", keywords: "dashboard bills ready drawer" },
    { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart", keywords: "till new order sell" },
    { href: "/outlet/tables", label: "Tables", icon: "Armchair", keywords: "floor bill bookings waitlist" },
    { href: "/outlet/deliveries", label: "Deliveries", icon: "Bike", keywords: "riders online orders" },
    { href: "/outlet/pos", label: "Cash drawer", icon: "Banknote", keywords: "float count close pay out" },
    { href: "/outlet/khata", label: "Khata (credit)", icon: "NotebookPen", keywords: "udhaar owed repayment" },
    DAILY,
  ] },
  Rider: { label: "Rider", icon: "Bike", does: "Sees only their own deliveries, the cash to collect and what they earned.", pages: [
    { href: "/outlet/rides", label: "My deliveries", icon: "Bike", keywords: "pick up delivered cash duty dashboard" },
  ] },
  FrontDesk: { label: "Front desk", icon: "BedDouble", does: "Hotel rooms, check-in, services and the guest register. Nothing of the restaurant.", pages: [HOTEL_DESK] },
};
/** What a role is called on screen. */
export const roleLabel = (role: string) => role === "Manager" ? "Outlet manager" : JOBS[role as Job]?.label ?? role;

/** What a hotel without a restaurant has no use for. Bills, khata, staff and the books stay. */
const RESTAURANT = ["/outlet", "/outlet/daily", "/outlet/assistant", "/outlet/till", "/outlet/counter", "/outlet/crm", "/outlet/tables", "/outlet/deliveries", "/outlet/kitchen", "/outlet/menu", "/outlet/menu-profit",
  "/outlet/buying", "/outlet/food-safety", "/outlet/customers", "/outlet/prime-cost"];

/** @property role Whose menu it is. @property hotel The outlet has rooms. @property only It has rooms and no restaurant. @property off Parts the restaurant doesn't have. */
export type OutletSite = { role: string; hotel: boolean; only: boolean; off?: readonly string[] | null };

const jobOf = (role: string): Work | undefined => role === "Manager" ? undefined : JOBS[role as Job];
/** The pages of someone's job. A cashier is also the front desk where there are rooms. */
function jobPages(work: Work, { role, hotel, only }: OutletSite): FramePage[] {
  if (role !== "Cashier" || !hotel) return work.pages;
  return only ? [HOTEL_DESK, ...work.pages.filter(p => !RESTAURANT.includes(p.href))] : [...work.pages, HOTEL_DESK];
}

/** What pages are called where stock and recipes aren't kept. */
const NO_STOCK: Record<string, string> = { "/outlet/kitchen": "Kitchen", "/outlet/menu": "Menu" };

/** The menu for one person at one outlet. */
export function outletGroups(site: OutletSite): FrameGroup[] {
  const { hotel, only } = site, work = jobOf(site.role);
  if (work) {
    // Someone whose whole job is a part that was switched off still lands somewhere: the page says why it's empty.
    const all = jobPages(work, site), pages = without(all, site.off);
    return [{ key: "work", title: work.label, icon: work.icon, pages: pages.length ? pages : all.slice(0, 1) }];
  }
  const shows = (g: FrameGroup, href: string) => only ? !RESTAURANT.includes(href) : g.key !== "hotel" || hotel;
  const named = (p: FramePage) => site.off?.includes("Stock") && NO_STOCK[p.href] ? { ...p, label: NO_STOCK[p.href] } : p;
  const groups = OUTLET_GROUPS.map(g => ({ ...g, pages: without(g.pages.filter(p => shows(g, p.href)), site.off).map(named) })).filter(g => g.pages.length > 0);
  if (!only) return groups;
  // The rooms come first, and what's left of the others gets a name that fits.
  const names: Record<string, { title: string; icon: string }> = { selling: { title: "Bills", icon: "Receipt" }, kitchen: { title: "Upkeep", icon: "Wrench" } };
  return groups.map(g => ({ ...g, ...names[g.key] })).sort((a, b) => Number(b.key === "hotel") - Number(a.key === "hotel"));
}

/** Up to four pages for the bar at the bottom of a phone. */
export const outletBar = (site: OutletSite) => jobOf(site.role) ? outletGroups(site)[0].pages.slice(0, 4) : site.only ? HOTEL_BAR : BAR;

/** Where signing in lands: a job's own dashboard. */
export const firstPage = (site: OutletSite) => outletGroups(site)[0].pages[0].href;
