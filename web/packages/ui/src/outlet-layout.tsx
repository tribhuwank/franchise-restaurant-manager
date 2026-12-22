"use client";
import "@fontsource-variable/josefin-sans";
import "./globals.css";
import "./outlet.css";
import "./design.css";
import NextLink from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { call } from "./api";
import { ThemeBoot, ThemeScript } from "./brand-boot";
import { Frame, findPage, type FrameGroup } from "./frame";
import { Gate, useAccount } from "./gate";
import { Icon } from "./icon";
import { useOutlets } from "./outlets";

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
export const OUTLET_PAGES = OUTLET_GROUPS.flatMap(g => g.pages);
const BAR = [
  { href: "/outlet", label: "Home", icon: "LayoutDashboard" },
  { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart" },
  { href: "/outlet/pos", label: "Bills", icon: "Receipt" },
  { href: "/outlet/kitchen", label: "Kitchen", icon: "ChefHat" },
];

/** The page frame of the outlet site: outlet sign-in, a sidebar of the outlet's own pages, and a header with search, notices and a quick "Take orders". */
export function OutletLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body className="outlet-site"><ThemeScript /><ThemeBoot /><Gate audience="outlet"><OutletShell>{children}</OutletShell></Gate></body>
    </html>
  );
}

type Notice = { id: number; read: boolean; urgent: boolean };
type Ops = { daily: { run: { completedAt: string | null } | null }[] };

function OutletShell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/outlet";
  const router = useRouter();
  const user = useAccount()?.user;
  const { outlets } = useOutlets();
  const outlet = outlets?.find(o => o.id === user?.outletId);
  const [unread, setUnread] = useState(0);
  const [routine, setRoutine] = useState<{ done: number; total: number } | null>(null);
  const [hotel, setHotel] = useState(false);
  const id = user?.outletId;
  // A restaurant without rooms never sees the hotel pages. Bills & cash, Settings leads to the switch.
  const groups = OUTLET_GROUPS.filter(g => g.key !== "hotel" || hotel || path.startsWith("/outlet/rooms"));

  useEffect(() => {
    if (!id) return;
    const load = () => {
      call<Notice[]>(`/api/outlets/${id}/notices`).then(n => setUnread(n.filter(x => !x.read).length)).catch(() => {});
      call<Ops>(`/api/outlets/${id}/ops`).then(o => setRoutine({ done: o.daily.filter(d => d.run?.completedAt).length, total: o.daily.length })).catch(() => {});
    };
    load();
    call<{ on: boolean }>(`/api/outlets/${id}/hotel/settings`).then(h => setHotel(h.on)).catch(() => {});
    const t = setInterval(load, 60_000);
    return () => clearInterval(t);
  }, [id, path]);

  // Search finds a page by name, or a customer by phone or name.
  const search = (text: string) => {
    const page = /^\d{4,}$/.test(text) ? undefined : findPage(groups, text);
    router.push(page ? page.href : `/outlet/customers?q=${encodeURIComponent(text)}`);
  };

  return (
    <Frame site="Outlet" home="/outlet" place={outlet?.name ?? "Your outlet"} role="Outlet manager" groups={groups} bar={BAR} allOpen
      isOn={href => href === "/outlet" ? path === "/outlet" || path === "/outlet/" : path === href || path.startsWith(href + "/")}
      path={path} link={NextLink} onSearch={search} searchHint="Find a page or a customer's phone" counts={{ "/outlet/notices": unread }}
      actions={<>
        <NextLink href="/outlet/notices" className="o-icon-btn o-bell" aria-label={`Notices${unread ? `, ${unread} unread` : ""}`}>
          <Icon name="Bell" />{unread > 0 && <em>{unread}</em>}
        </NextLink>
        <NextLink href="/outlet/till" className="o-btn primary o-cta"><Icon name="Plus" size={18} />Take orders</NextLink>
      </>}
      sideTop={<div className="o-store">
        <i><Icon name="Store" size={18} /></i>
        <span><b>{outlet?.name ?? "Your outlet"}</b><small>{outlet?.city ?? ""}</small></span>
      </div>}
      sideFoot={routine && routine.total > 0 && (
        <NextLink href="/outlet/daily" className="o-routine">
          <b>Today&apos;s routine</b>
          <span>{routine.done} / {routine.total} checklists done</span>
          <i><em style={{ width: `${Math.round(100 * routine.done / routine.total)}%` }} /></i>
        </NextLink>
      )}>
      {children}
    </Frame>
  );
}
