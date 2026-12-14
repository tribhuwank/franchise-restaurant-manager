"use client";
import Link from "./link";
import { usePathname } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { AREAS, areaFor } from "./areas";
import { useAccount } from "./gate";
import { Icon } from "./icon";

const ROLE: Record<string, string> = { Owner: "Owner", HeadOffice: "Head office", Manager: "Outlet manager" };
/** The one page an outlet manager uses on this site. */
export const OUTLET_PAGE = "/outlet";

/** Head office frame: area pills across the top, the area's pages down the left, and the page in the middle. */
export function Shell({ children }: { children: ReactNode }) {
  const path = usePathname() ?? "/";
  const area = areaFor(path);
  const account = useAccount();
  const user = account?.user;
  const initials = (user?.displayName ?? "?").split(/\s+/).map(w => w[0]).slice(0, 2).join("").toUpperCase();
  // Managers get their own outlet's dashboard and nothing else; head office pages would only answer "forbidden".
  const outletOnly = user?.role === "Manager";
  const away = outletOnly && path !== OUTLET_PAGE && !path.startsWith(OUTLET_PAGE + "/");
  useEffect(() => { if (away) window.location.replace(OUTLET_PAGE); }, [away]);
  if (away) return null;

  return (
    <div className="app">
      <header className={outletOnly ? "topbar solo" : "topbar"}>
        <Link href={outletOnly ? OUTLET_PAGE : "/"} className="brand">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src="/emblem.png" alt="" />
          <span>Nepali Grains<small>{outletOnly ? "Outlet" : "Head office"}</small></span>
        </Link>
        {!outletOnly && <nav className="area-pills" aria-label="Areas">
          {AREAS.map(a => (
            <Link key={a.key} href={a.home} className={a.key === area.key ? "on" : undefined} aria-current={a.key === area.key ? "page" : undefined}>{a.label}</Link>
          ))}
        </nav>}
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
      <div className={outletOnly ? "frame solo" : "frame"}>
        {!outletOnly && <aside className="side" aria-label={`${area.label} pages`}>
          <p className="side-title"><Icon name={area.icon} />{area.label}</p>
          <nav>
            {area.pages.map(p => {
              const on = p.href === "/" ? path === "/" : path === p.href || path.startsWith(p.href + "/");
              return <Link key={p.href} href={p.href} className={on ? "on" : undefined} aria-current={on ? "page" : undefined}><Icon name={p.icon} />{p.label}</Link>;
            })}
          </nav>
        </aside>}
        <main>
          {account?.note && <p className="notice">{account.note}</p>}
          {children}
        </main>
      </div>
      {!outletOnly && <nav className="bottombar" aria-label="Areas">
        {AREAS.map(a => (
          <Link key={a.key} href={a.home} className={a.key === area.key ? "on" : undefined}><Icon name={a.icon} size={20} /><span>{a.label.split(" ")[0]}</span></Link>
        ))}
      </nav>}
    </div>
  );
}
