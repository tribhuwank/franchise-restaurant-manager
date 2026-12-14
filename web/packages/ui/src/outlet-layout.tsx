"use client";
import "@fontsource-variable/josefin-sans";
import "./globals.css";
import NextLink from "next/link";
import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { Gate, useAccount } from "./gate";
import { Icon } from "./icon";
import { useOutlets } from "./outlets";

/** The outlet manager's site: its own pages, all inside the outlet app. */
export const OUTLET_PAGES = [
  { href: "/outlet", label: "Dashboard", icon: "LayoutDashboard" },
  { href: "/outlet/kitchen", label: "Kitchen", icon: "ChefHat" },
  { href: "/outlet/staff", label: "Staff", icon: "Users" },
  { href: "/outlet/payroll", label: "Payroll", icon: "CreditCard" },
  { href: "/outlet/accounts", label: "Accounts", icon: "Landmark" },
];
const isOn = (path: string, href: string) => href === "/outlet" ? path === "/outlet" || path === "/outlet/" : path === href || path.startsWith(href + "/");

/** The page frame of the outlet site: outlet sign-in, a brown outlet header, and the outlet's own pages. Nothing from head office. */
export function OutletLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body className="outlet-site"><Gate audience="outlet"><OutletShell>{children}</OutletShell></Gate></body>
    </html>
  );
}

function OutletShell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/outlet";
  const account = useAccount();
  const user = account?.user;
  const { outlets } = useOutlets();
  const outlet = outlets?.find(o => o.id === user?.outletId);
  const initials = (user?.displayName ?? "?").split(/\s+/).map(w => w[0]).slice(0, 2).join("").toUpperCase();

  return (
    <div className="app">
      <header className="topbar outlet-bar">
        <NextLink href="/outlet" className="brand">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src="/emblem.png" alt="" />
          <span>{outlet?.name ?? "Nepali Grains"}<small>{outlet ? `Nepali Grains · ${outlet.city}` : "Outlet"}</small></span>
        </NextLink>
        <nav className="area-pills" aria-label="Outlet pages">
          {OUTLET_PAGES.map(p => (
            <NextLink key={p.href} href={p.href} className={isOn(path, p.href) ? "on" : undefined} aria-current={isOn(path, p.href) ? "page" : undefined}>{p.label}</NextLink>
          ))}
        </nav>
        {user && (
          <details className="me">
            <summary><span className="avatar">{initials}</span><span className="me-name">{user.displayName}<small>Outlet manager</small></span><Icon name="ChevronDown" size={16} /></summary>
            <div className="me-menu">
              <button type="button" onClick={account.changePassword}><Icon name="KeyRound" size={16} />Change password</button>
              <button type="button" onClick={account.signOut}><Icon name="LogOut" size={16} />Sign out</button>
            </div>
          </details>
        )}
      </header>
      <div className="frame solo">
        <main>
          {account?.note && <p className="notice">{account.note}</p>}
          {children}
        </main>
      </div>
      <nav className="bottombar" aria-label="Outlet pages">
        {OUTLET_PAGES.map(p => (
          <NextLink key={p.href} href={p.href} className={isOn(path, p.href) ? "on" : undefined}><Icon name={p.icon} size={20} /><span>{p.label}</span></NextLink>
        ))}
      </nav>
    </div>
  );
}
