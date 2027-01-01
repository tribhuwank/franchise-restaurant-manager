"use client";
import "@fontsource-variable/josefin-sans";
import "./globals.css";
import "./outlet.css";
import "./design.css";
import NextLink from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { call } from "./api";
import { ThemeBoot, ThemeScript } from "./brand-boot";
import { Frame, findPage } from "./frame";
import { Gate, useAccount } from "./gate";
import { Icon } from "./icon";
import { firstPage, outletBar, outletGroups, roleLabel } from "./outlet-pages";
import { NotInPackage } from "./not-in-package";
import { useOutlets } from "./outlets";
import { missing, partOf } from "./part-pages";
import SiteLink, { useGo } from "./site-link";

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
  const go = useGo();
  const user = useAccount()?.user;
  const { outlets, error } = useOutlets();
  const outlet = outlets?.find(o => o.id === user?.outletId);
  const [unread, setUnread] = useState(0);
  const [routine, setRoutine] = useState<{ done: number; total: number } | null>(null);
  const [hotel, setHotel] = useState<{ on: boolean; only: boolean } | null>(null);
  const id = user?.outletId;
  const role = user?.role ?? "Manager", manager = role === "Manager", desk = role === "FrontDesk";
  const off = outlet?.off ?? null;
  const site = { role, hotel: !!hotel?.on, only: !!hotel?.only, off };
  const groups = outletGroups(site);
  const home = firstPage(site);
  const isOn = (href: string) => href === "/outlet" ? path === "/outlet" || path === "/outlet/" : path === href || path.startsWith(href + "/");
  // An old bookmark, or the address without a page: go to the first page this person has. Until the outlet's settings are in, the restaurant's home page would flash up at a hotel.
  const away = !groups.some(g => g.pages.some(p => isOn(p.href))) && !missing(path, off);
  const waiting = away || (manager && hotel === null && isOn("/outlet"));
  // Not before the settings are in either: a page that depends on them, opened from a bookmark or refreshed, would be sent away. Only the manager's and cashier's pages depend on them.
  const known = (!manager && role !== "Cashier") || hotel !== null;
  useEffect(() => { if (away && known) go(home, true); }, [away, known, home]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (!id) return;
    const load = () => {
      if (manager) call<Notice[]>(`/api/outlets/${id}/notices`).then(n => setUnread(n.filter(x => !x.read).length)).catch(() => {});
      if (manager || role === "Cashier" || role === "Cook") call<Ops>(`/api/outlets/${id}/ops`).then(o => setRoutine({ done: o.daily.filter(d => d.run?.completedAt).length, total: o.daily.length })).catch(() => {});
    };
    load();
    call<{ on: boolean; only: boolean }>(`/api/outlets/${id}/hotel/settings`).then(setHotel).catch(() => setHotel(h => h ?? { on: false, only: false }));
    const t = setInterval(load, 60_000);
    return () => clearInterval(t);
  }, [id, path, role, manager]);

  const guests = desk || site.only;
  // Search finds a page by name, or a customer (at a hotel, a guest's booking) by phone or name.
  const search = (text: string) => {
    const page = /^\d{4,}$/.test(text) ? undefined : findPage(groups, text);
    // Only the manager has the customer list; everyone else's box finds pages.
    if (!page && !guests && !manager) return;
    go(page ? page.href : `${guests ? "/hotel-desk/front-desk" : "/outlet/customers"}?q=${encodeURIComponent(text)}`);
  };

  return (
    <Frame site="Outlet" home={home} place={outlet?.name ?? "Your outlet"} role={roleLabel(role)} groups={groups} bar={outletBar(site)} allOpen
      isOn={isOn}
      path={path} link={SiteLink} onSearch={search} searchHint={guests ? "Find a page or a guest" : !manager ? "Find a page" : "Find a page or a customer's phone"} counts={{ "/outlet/notices": unread }}
      actions={<>
        {manager && <NextLink href="/outlet/notices" className="o-icon-btn o-bell" aria-label={`Notices${unread ? `, ${unread} unread` : ""}`}>
          <Icon name="Bell" />{unread > 0 && <em>{unread}</em>}
        </NextLink>}
        {!guests && !waiting && groups.some(g => g.pages.some(p => p.href === "/outlet/till")) && <NextLink href="/outlet/till" className="o-btn primary o-cta"><Icon name="Plus" size={18} />Take orders</NextLink>}
      </>}
      sideTop={<div className="o-store">
        <i><Icon name="Store" size={18} /></i>
        <span><b>{outlet?.name ?? "Your outlet"}</b><small>{outlet?.city ?? ""}</small></span>
      </div>}
      sideFoot={!guests && routine && routine.total > 0 && (
        <NextLink href="/outlet/daily" className="o-routine">
          <b>Today&apos;s routine</b>
          <span>{routine.done} / {routine.total} checklists done</span>
          <i><em style={{ width: `${Math.round(100 * routine.done / routine.total)}%` }} /></i>
        </NextLink>
      )}>
      {waiting || (partOf(path) && !outlets && !error) ? null : <NotInPackage path={path} off={off}>{children}</NotInPackage>}
    </Frame>
  );
}
