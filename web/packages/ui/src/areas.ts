// The head office site is split into areas. Each area is its own part of the site (and later its own app),
// with its own pages in the left sidebar. Keep this list the single source for navigation.
import { without } from "./part-pages.ts";
export type Page = { href: string; label: string; icon: string };
export type Area = { key: string; label: string; icon: string; home: string; pages: Page[] };

export const AREAS: Area[] = [
  { key: "home", label: "Dashboard", icon: "LayoutDashboard", home: "/", pages: [
    { href: "/", label: "Today", icon: "LayoutDashboard" },
    { href: "/insights", label: "Owner dashboard", icon: "LineChart" },
    { href: "/franchise", label: "Franchise operations", icon: "Building2" },
    { href: "/assistant", label: "Assistant", icon: "Sparkles" },
  ] },
  { key: "sell", label: "Sell", icon: "ShoppingBag", home: "/sales", pages: [
    { href: "/sales", label: "Sales", icon: "BarChart3" },
    { href: "/orders", label: "Orders", icon: "Receipt" },
    { href: "/tables", label: "Tables", icon: "Armchair" },
    { href: "/delivery", label: "Delivery", icon: "Truck" },
    { href: "/live", label: "Live map", icon: "MapPin" },
    { href: "/areas", label: "Delivery areas", icon: "Map" },
    { href: "/table-qr", label: "Table QR", icon: "QrCode" },
    { href: "/catering-orders", label: "Catering", icon: "Soup" },
  ] },
  { key: "menu", label: "Menu & supply", icon: "ChefHat", home: "/menu", pages: [
    { href: "/menu", label: "Central menu", icon: "Utensils" },
    { href: "/ar-menu", label: "AR menu", icon: "Box" },
    { href: "/costing", label: "Recipe costs", icon: "Calculator" },
    { href: "/central-kitchen", label: "Central kitchen", icon: "Factory" },
    { href: "/ready-to-cook", label: "Ready to Cook", icon: "CookingPot" },
    { href: "/suppliers", label: "Suppliers", icon: "Package" },
    { href: "/waste", label: "Waste", icon: "Trash2" },
  ] },
  { key: "money", label: "Money", icon: "Wallet", home: "/accounts", pages: [
    { href: "/accounts", label: "Accounts", icon: "Landmark" },
    { href: "/royalties", label: "Royalties", icon: "Coins" },
    { href: "/wallets", label: "Wallets", icon: "Wallet" },
    { href: "/gift-cards", label: "Gift cards", icon: "Gift" },
  ] },
  { key: "people", label: "People", icon: "Users", home: "/payroll", pages: [
    { href: "/payroll", label: "Payroll", icon: "CreditCard" },
    { href: "/training", label: "Training", icon: "GraduationCap" },
    { href: "/operations", label: "Operations", icon: "ClipboardCheck" },
    { href: "/equipment", label: "Equipment", icon: "Wrench" },
  ] },
  { key: "growth", label: "Growth", icon: "Megaphone", home: "/offers", pages: [
    { href: "/offers", label: "Offers", icon: "Tag" },
    { href: "/campaigns", label: "Campaigns", icon: "Megaphone" },
    { href: "/ratings", label: "Ratings", icon: "Star" },
    { href: "/complaints", label: "Complaints", icon: "MessageSquareWarning" },
    { href: "/franchise-sales", label: "Franchise sales", icon: "Handshake" },
  ] },
  { key: "admin", label: "Admin", icon: "Settings", home: "/outlets", pages: [
    { href: "/outlets", label: "Outlets", icon: "Store" },
    { href: "/users", label: "Users", icon: "UserCog" },
    { href: "/notices", label: "Notices to outlets", icon: "Megaphone" },
    { href: "/settings", label: "Settings", icon: "Settings" },
    { href: "/connections", label: "Other software", icon: "Plug" },
    { href: "/theme", label: "Theme & logo", icon: "Flag" },
    { href: "/data", label: "Your data", icon: "Download" },
    { href: "/audit", label: "Audit log", icon: "ScrollText" },
  ] },
];

/** The areas of a restaurant that doesn't have every part. */
export function areasWithout(off?: readonly string[] | null): Area[] {
  return AREAS.map(a => { const pages = without(a.pages, off); return { ...a, pages, home: pages.some(p => p.href === a.home) ? a.home : pages[0]?.href }; }).filter(a => a.pages.length > 0);
}

/** The area a path belongs to: the one with the longest matching page prefix. */
export function areaFor(path: string): Area {
  let best: { area: Area; len: number } = { area: AREAS[0], len: 0 };
  for (const area of AREAS) for (const p of area.pages) {
    const hit = p.href === "/" ? path === "/" : path === p.href || path.startsWith(p.href + "/");
    if (hit && p.href.length > best.len) best = { area, len: p.href.length };
  }
  return best.area;
}
