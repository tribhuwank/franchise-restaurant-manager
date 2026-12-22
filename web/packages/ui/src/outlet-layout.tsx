"use client";
import "@fontsource-variable/josefin-sans";
import "./globals.css";
import "./outlet.css";
import NextLink from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { call } from "./api";
import { BrandLogo, BrandName, ThemeBoot, ThemeScript } from "./brand-boot";
import { Gate, useAccount } from "./gate";
import { Icon } from "./icon";
import { useOutlets } from "./outlets";

type Page = { href: string; label: string; icon: string; keywords?: string };
/** The outlet manager's site, grouped the way a shift runs. Nothing from head office. */
export const OUTLET_GROUPS: { title: string; pages: Page[] }[] = [
  { title: "Today", pages: [
    { href: "/outlet", label: "Home", icon: "LayoutDashboard", keywords: "dashboard sales overview" },
    { href: "/outlet/daily", label: "Daily routine", icon: "ListChecks", keywords: "opening closing checklist day close" },
    { href: "/outlet/notices", label: "Notices", icon: "Megaphone", keywords: "head office messages" },
  ] },
  { title: "Selling", pages: [
    { href: "/outlet/till", label: "Take orders", icon: "ShoppingCart", keywords: "pos till new order sell" },
    { href: "/outlet/crm", label: "Guests & floor", icon: "Sparkles", keywords: "front of house crm guests floor allergies waitlist concierge vip" },
    { href: "/outlet/pos", label: "Bills & cash", icon: "Receipt", keywords: "pos bills refunds voids till drawer cash up" },
    { href: "/outlet/tables", label: "Tables & bookings", icon: "Armchair", keywords: "floor reservations waitlist qr" },
    { href: "/outlet/deliveries", label: "Deliveries", icon: "Bike", keywords: "riders online orders delivery" },
  ] },
  { title: "Kitchen", pages: [
    { href: "/outlet/kitchen", label: "Kitchen & stock", icon: "ChefHat", keywords: "tickets stock waste equipment purchase" },
    { href: "/outlet/menu", label: "Menu & recipes", icon: "BookOpen", keywords: "dishes recipe ingredients cost" },
    { href: "/outlet/menu-profit", label: "Menu profit", icon: "TrendingUp", keywords: "menu engineering margin stars plowhorse puzzle dog plate cost" },
    { href: "/outlet/buying", label: "Buying & suppliers", icon: "Truck", keywords: "purchase orders vendor invoice grn three way match sla price rise" },
    { href: "/outlet/food-safety", label: "Food safety", icon: "Thermometer", keywords: "haccp temperature fridge freezer cold chain sensor log hot holding" },
    { href: "/outlet/maintenance", label: "Maintenance", icon: "Wrench", keywords: "equipment repair service breakdown qr sticker asset preventive" },
  ] },
  { title: "People", pages: [
    { href: "/outlet/staff", label: "Staff", icon: "Users", keywords: "team rota attendance sign-ins" },
    { href: "/outlet/shifts", label: "Shifts & labour", icon: "Repeat", keywords: "shift swap labour forecast rota cost staffing" },
    { href: "/outlet/payroll", label: "Payroll", icon: "HandCoins", keywords: "pay salary" },
    { href: "/outlet/customers", label: "Customers", icon: "Star", keywords: "loyalty points wallet complaints ratings" },
  ] },
  { title: "Money", pages: [
    { href: "/outlet/day-close", label: "Day close (Z-report)", icon: "Receipt", keywords: "z report end of day tax vat gst commission petty cash" },
    { href: "/outlet/prime-cost", label: "Prime cost", icon: "BarChart3", keywords: "food labour cost percentage benchmark" },
    { href: "/outlet/accounts", label: "Accounts", icon: "Landmark", keywords: "profit loss expenses tax books" },
  ] },
];
export const OUTLET_PAGES = OUTLET_GROUPS.flatMap(g => g.pages);
const PHONE_BAR = ["/outlet", "/outlet/till", "/outlet/pos", "/outlet/kitchen"];
const isOn = (path: string, href: string) => href === "/outlet" ? path === "/outlet" || path === "/outlet/" : path === href || path.startsWith(href + "/");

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
  const account = useAccount();
  const user = account?.user;
  const { outlets } = useOutlets();
  const outlet = outlets?.find(o => o.id === user?.outletId);
  const initials = (user?.displayName ?? "?").split(/\s+/).map(w => w[0]).slice(0, 2).join("").toUpperCase();
  const [menuOpen, setMenuOpen] = useState(false);
  const [unread, setUnread] = useState(0);
  const [routine, setRoutine] = useState<{ done: number; total: number } | null>(null);
  const [q, setQ] = useState("");
  const id = user?.outletId;

  useEffect(() => {
    if (!id) return;
    const load = () => {
      call<Notice[]>(`/api/outlets/${id}/notices`).then(n => setUnread(n.filter(x => !x.read).length)).catch(() => {});
      call<Ops>(`/api/outlets/${id}/ops`).then(o => setRoutine({ done: o.daily.filter(d => d.run?.completedAt).length, total: o.daily.length })).catch(() => {});
    };
    load();
    const t = setInterval(load, 60_000);
    return () => clearInterval(t);
  }, [id, path]);

  // Closing the phone menu when the page changes.
  // eslint-disable-next-line react-hooks/set-state-in-effect
  useEffect(() => setMenuOpen(false), [path]);

  const hour = new Date().getHours();
  const greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
  const first = user?.displayName ?? "";

  // Search finds a page by name, or a customer by phone or name.
  const search = (e: FormEvent) => {
    e.preventDefault();
    const t = q.trim().toLowerCase();
    if (!t) return;
    const page = OUTLET_PAGES.find(p => p.label.toLowerCase().includes(t) || p.keywords?.includes(t));
    router.push(page && !/^\d{4,}$/.test(t) ? page.href : `/outlet/customers?q=${encodeURIComponent(q.trim())}`);
    setQ("");
  };

  return (
    <div className={`o-app${menuOpen ? " menu-open" : ""}`}>
      <aside className="o-side" aria-label="Outlet menu">
        <NextLink href="/outlet" className="o-brand">
          <BrandLogo />
          <span><BrandName /><small>Outlet</small></span>
        </NextLink>
        <div className="o-store">
          <i><Icon name="Store" size={18} /></i>
          <span><b>{outlet?.name ?? "Your outlet"}</b><small>{outlet ? `${outlet.city}` : ""}</small></span>
        </div>
        <nav>
          {OUTLET_GROUPS.map(g => (
            <div key={g.title} className="o-group">
              <p>{g.title}</p>
              {g.pages.map(p => (
                <NextLink key={p.href} href={p.href} className={isOn(path, p.href) ? "on" : undefined} aria-current={isOn(path, p.href) ? "page" : undefined}>
                  <Icon name={p.icon} size={18} /><span>{p.label}</span>
                  {p.href === "/outlet/notices" && unread > 0 && <em className="o-count">{unread}</em>}
                </NextLink>
              ))}
            </div>
          ))}
        </nav>
        {routine && routine.total > 0 && (
          <NextLink href="/outlet/daily" className="o-routine">
            <b>Today&apos;s routine</b>
            <span>{routine.done} / {routine.total} checklists done</span>
            <i><em style={{ width: `${Math.round(100 * routine.done / routine.total)}%` }} /></i>
            <u>{routine.done === routine.total ? "All done" : "Open checklists"}</u>
          </NextLink>
        )}
        {user && (
          <details className="o-me">
            <summary><span className="avatar">{initials}</span><span>{user.displayName}<small>Outlet manager</small></span><Icon name="ChevronDown" size={16} /></summary>
            <div className="o-me-menu">
              <button type="button" onClick={account.changePassword}><Icon name="KeyRound" size={16} />Change password</button>
              <button type="button" onClick={account.signOut}><Icon name="LogOut" size={16} />Sign out</button>
            </div>
          </details>
        )}
      </aside>
      <div className="o-scrim" onClick={() => setMenuOpen(false)} aria-hidden />
      <div className="o-main">
        <header className="o-top">
          <button type="button" className="o-icon-btn o-burger" onClick={() => setMenuOpen(true)} aria-label="Open menu"><Icon name="Menu" /></button>
          <div className="o-welcome"><b>{greeting}{first ? `, ${first}` : ""}</b><small>{outlet?.name ?? ""} · {new Date().toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long" })}</small></div>
          <form className="o-search" onSubmit={search} role="search">
            <Icon name="Search" size={16} />
            <input value={q} onChange={e => setQ(e.target.value)} placeholder="Search pages or a customer's phone" aria-label="Search" />
          </form>
          <NextLink href="/outlet/notices" className="o-icon-btn o-bell" aria-label={`Notices${unread ? `, ${unread} unread` : ""}`}>
            <Icon name="Bell" />{unread > 0 && <em>{unread}</em>}
          </NextLink>
          <NextLink href="/outlet/till" className="o-btn primary o-cta"><Icon name="Plus" size={18} />Take orders</NextLink>
        </header>
        <main className="o-page">
          {account?.note && <p className="notice">{account.note}</p>}
          {children}
        </main>
      </div>
      <nav className="o-bottom" aria-label="Main pages">
        {PHONE_BAR.map(h => OUTLET_PAGES.find(p => p.href === h)!).map(p => (
          <NextLink key={p.href} href={p.href} className={isOn(path, p.href) ? "on" : undefined}><Icon name={p.icon} size={20} /><span>{p.label.replace(" & cash", "").replace(" & stock", "")}</span></NextLink>
        ))}
        <button type="button" onClick={() => setMenuOpen(true)} className={!PHONE_BAR.some(h => isOn(path, h)) ? "on" : undefined}><Icon name="Menu" size={20} /><span>More</span></button>
      </nav>
    </div>
  );
}
