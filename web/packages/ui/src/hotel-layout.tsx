"use client";
import "@fontsource-variable/josefin-sans";
import "./globals.css";
import "./outlet.css";
import "./design.css";
import { usePathname } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { call } from "./api";
import { ThemeBoot, ThemeScript } from "./brand-boot";
import { Frame, findPage } from "./frame";
import { Gate, useAccount } from "./gate";
import { HOTEL_BAR, HOTEL_ROLES, hotelGroups } from "./hotel-pages";
import { Icon } from "./icon";
import { roleLabel } from "./outlet-pages";
import { NotInPackage } from "./not-in-package";
import { useOutlets } from "./outlets";
import SiteLink, { useGo } from "./site-link";

/** The page frame of the hotel's own site: the hotel sign-in, and a menu of only the hotel's pages. */
export function HotelLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body className="outlet-site"><ThemeScript /><ThemeBoot /><Gate audience="hotel"><HotelShell>{children}</HotelShell></Gate></body>
    </html>
  );
}

function HotelShell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/hotel-desk";
  const go = useGo();
  const user = useAccount()?.user;
  const { outlets } = useOutlets();
  const outlet = outlets?.find(o => o.id === user?.outletId);
  const [only, setOnly] = useState(false);
  const id = user?.outletId, role = user?.role ?? "";
  // Someone signed in on the outlet site who doesn't work in the hotel goes back to their own dashboard.
  const allowed = HOTEL_ROLES.includes(role);
  const groups = hotelGroups(role, only, outlet?.off);
  const isOn = (href: string) => href === "/hotel-desk" ? path.replace(/\/$/, "") === href : path === href || path.startsWith(href + "/");
  const known = groups.some(g => g.pages.some(p => isOn(p.href)));
  useEffect(() => { if (!allowed) go("/outlet", true); else if (!known) go("/hotel-desk", true); }); // both leave this page, so it runs once
  useEffect(() => {
    if (id && allowed) call<{ only: boolean }>(`/api/outlets/${id}/hotel/settings`).then(s => setOnly(s.only)).catch(() => {});
  }, [id, allowed, path]);

  // A page by its name, or a guest's booking by phone, name or number.
  const search = (text: string) => {
    const page = /^\d{4,}$/.test(text) ? undefined : findPage(groups, text);
    go(page ? page.href : `/hotel-desk/front-desk?q=${encodeURIComponent(text)}`);
  };
  if (!allowed) return null;
  return (
    <Frame site="Hotel" home="/hotel-desk" place={outlet?.name ?? "Your hotel"} role={roleLabel(role)} groups={groups} bar={HOTEL_BAR} allOpen isOn={isOn} path={path} link={SiteLink}
      onSearch={search} searchHint="Find a page or a guest"
      sideTop={<div className="o-store">
        <i><Icon name="BedDouble" size={18} /></i>
        <span><b>{outlet?.name ?? "Your hotel"}</b><small>{outlet?.city ?? ""}</small></span>
      </div>}>
      {known && outlets ? <NotInPackage path={path} off={outlet?.off ?? null}>{children}</NotInPackage> : null}
    </Frame>
  );
}
