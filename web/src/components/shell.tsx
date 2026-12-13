"use client";
import Link from "next/link";
import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { AREAS, areaFor } from "@/lib/areas";
import { useAccount } from "@/components/gate";
import { Icon } from "@/components/icon";

const ROLE: Record<string, string> = { Owner: "Owner", HeadOffice: "Head office" };

/** Head office frame: area pills across the top, the area's pages down the left, and the page in the middle. */
export function Shell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/";
  const area = areaFor(path);
  const account = useAccount();
  const user = account?.user;
  const initials = (user?.displayName ?? "?").split(/\s+/).map(w => w[0]).slice(0, 2).join("").toUpperCase();

  return (
    <div className="app">
      <header className="topbar">
        <Link href="/" className="brand">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src="/emblem.png" alt="" />
          <span>Nepali Grains<small>Head office</small></span>
        </Link>
        <nav className="area-pills" aria-label="Areas">
          {AREAS.map(a => (
            <Link key={a.key} href={a.home} className={a.key === area.key ? "on" : undefined} aria-current={a.key === area.key ? "page" : undefined}>{a.label}</Link>
          ))}
        </nav>
        {user && (
          <details className="me">
            <summary><span className="avatar">{initials}</span><span className="me-name">{user.displayName}<small>{ROLE[user.role] ?? user.role}</small></span><Icon name="ChevronDown" size={16} /></summary>
            <div className="me-menu">
              <button type="button" onClick={account.changePassword}><Icon name="KeyRound" size={16} />Change password</button>
              <button type="button" onClick={account.signOut}><Icon name="LogOut" size={16} />Sign out</button>
            </div>
          </details>
        )}
      </header>
      <div className="frame">
        <aside className="side" aria-label={`${area.label} pages`}>
          <p className="side-title"><Icon name={area.icon} />{area.label}</p>
          <nav>
            {area.pages.map(p => {
              const on = p.href === "/" ? path === "/" : path === p.href || path.startsWith(p.href + "/");
              return <Link key={p.href} href={p.href} className={on ? "on" : undefined} aria-current={on ? "page" : undefined}><Icon name={p.icon} />{p.label}</Link>;
            })}
          </nav>
        </aside>
        <main>
          {account?.note && <p className="notice">{account.note}</p>}
          {children}
        </main>
      </div>
      <nav className="bottombar" aria-label="Areas">
        {AREAS.map(a => (
          <Link key={a.key} href={a.home} className={a.key === area.key ? "on" : undefined}><Icon name={a.icon} size={20} /><span>{a.label.split(" ")[0]}</span></Link>
        ))}
      </nav>
    </div>
  );
}
