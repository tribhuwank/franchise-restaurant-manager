"use client";
import { useEffect, useId, useState, type ComponentType, type FormEvent, type ReactNode } from "react";
import { useAccount } from "./gate";
import { Icon } from "./icon";
import { BrandLogo, BrandName } from "./brand-boot";
import { useTableCards } from "./table-cards";

export type FramePage = { href: string; label: string; icon: string; keywords?: string };
export type FrameGroup = { key: string; title: string; icon: string; pages: FramePage[] };
type LinkType = ComponentType<{ href: string; className?: string; children: ReactNode; "aria-current"?: "page"; "aria-label"?: string }>;

type Props = {
  /** Which site this is, under the brand name: "Head office" or "Outlet". */
  site: string;
  /** Where the logo goes. */
  home: string;
  /** Shown under the greeting, and as the title on phones (the outlet's name, or "Head office"). */
  place: string;
  role: string;
  groups: FrameGroup[];
  /** Up to four pages on the phone's bottom bar. Everything else is behind "More". A `group` lights up for any page in that group. */
  bar: { href: string; label: string; icon: string; group?: string }[];
  isOn: (href: string) => boolean;
  path: string;
  link: LinkType;
  /** Start with every group open (a short menu) instead of only the current one. */
  allOpen?: boolean;
  onSearch: (text: string) => void;
  searchHint: string;
  counts?: Record<string, number>;
  /** The top right buttons: notices, the main action. */
  actions?: ReactNode;
  /** Above the menu, for example the outlet's name. */
  sideTop?: ReactNode;
  /** Under the menu, for example today's routine. */
  sideFoot?: ReactNode;
  children: ReactNode;
};

/**
 * The page frame every signed-in site uses, so head office and the outlet site are laid out the same way.
 * Phones: a slim top bar, the current section's pages as a row you can swipe, and a bottom bar with "More" for the full menu.
 * From 961px: the full menu down the left and search on top.
 */
export function Frame({ site, home, place, role, groups, bar, isOn, path, link: L, allOpen, onSearch, searchHint, counts, actions, sideTop, sideFoot, children }: Props) {
  const account = useAccount();
  const user = account?.user;
  const [menuOpen, setMenuOpen] = useState(false);
  const [toggled, setToggled] = useState<Record<string, boolean>>({});
  const [q, setQ] = useState("");
  const listId = useId();
  useTableCards();

  // Closing the phone menu when the page changes.
  // eslint-disable-next-line react-hooks/set-state-in-effect
  useEffect(() => setMenuOpen(false), [path]);
  useEffect(() => {
    if (!menuOpen) return;
    const k = (e: KeyboardEvent) => { if (e.key === "Escape") setMenuOpen(false); };
    window.addEventListener("keydown", k);
    document.body.style.overflow = "hidden";
    return () => { window.removeEventListener("keydown", k); document.body.style.overflow = ""; };
  }, [menuOpen]);
  // Keep the current page in view in the swipeable row.
  useEffect(() => {
    const row = document.querySelector<HTMLElement>(".f-tabs"), on = row?.querySelector<HTMLElement>("[aria-current]");
    if (row && on) row.scrollLeft = on.offsetLeft - (row.clientWidth - on.clientWidth) / 2;
  }, [path]);

  const group = groups.find(g => g.pages.some(p => isOn(p.href))) ?? groups[0];
  const initials = (user?.displayName ?? "?").split(/\s+/).map(w => w[0]).slice(0, 2).join("").toUpperCase();
  const now = new Date();
  const greeting = now.getHours() < 12 ? "Good morning" : now.getHours() < 17 ? "Good afternoon" : "Good evening";
  const barOn = (b: Props["bar"][number]) => b.group ? b.group === group.key : isOn(b.href);

  const search = (e: FormEvent) => {
    e.preventDefault();
    if (!q.trim()) return;
    onSearch(q.trim());
    setQ("");
  };

  return (
    <div className={`f-app${menuOpen ? " menu-open" : ""}`}>
      <aside className="f-side" id="site-menu" aria-label={`${site} menu`}>
        <div className="f-side-top">
          <L href={home} className="f-brand"><BrandLogo /><span><BrandName /><small>{site}</small></span></L>
          <button type="button" className="o-icon-btn f-close" onClick={() => setMenuOpen(false)} aria-label="Close menu"><Icon name="X" /></button>
        </div>
        {sideTop}
        <nav aria-label="All pages">
          {groups.map(g => {
            const open = toggled[g.key] ?? (allOpen || g.key === group.key);
            return (
              <div key={g.key} className="f-group">
                <button type="button" className={`f-group-head${g.key === group.key ? " here" : ""}`} aria-expanded={open} onClick={() => setToggled(t => ({ ...t, [g.key]: !open }))}>
                  <Icon name={g.icon} size={18} /><span>{g.title}</span><Icon name="ChevronDown" size={16} className="f-chevron" />
                </button>
                {open && g.pages.map(p => (
                  <L key={p.href} href={p.href} className={isOn(p.href) ? "on" : undefined} aria-current={isOn(p.href) ? "page" : undefined}>
                    <Icon name={p.icon} size={18} /><span>{p.label}</span>
                    {counts?.[p.href] ? <em className="o-count">{counts[p.href]}</em> : null}
                  </L>
                ))}
              </div>
            );
          })}
        </nav>
        {sideFoot}
        {user && (
          <details className="f-me">
            <summary><span className="avatar">{initials}</span><span>{user.displayName}<small>{role}</small></span><Icon name="ChevronDown" size={16} /></summary>
            <div className="f-me-menu">
              <button type="button" onClick={account.changePassword}><Icon name="KeyRound" size={16} />Change password</button>
              <button type="button" onClick={account.twoStep}><Icon name="ShieldCheck" size={16} />Two-step sign-in</button>
              <button type="button" onClick={account.signOut}><Icon name="LogOut" size={16} />Sign out</button>
            </div>
          </details>
        )}
      </aside>
      <div className="f-scrim" onClick={() => setMenuOpen(false)} aria-hidden />
      <div className="f-main">
        <header className="f-top">
          <L href={home} className="f-top-logo" aria-label="Home"><BrandLogo /></L>
          <div className="f-welcome">
            <b className="f-wide">{greeting}{user ? `, ${user.displayName}` : ""}</b><small className="f-wide">{place} · {now.toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long" })}</small>
            <b className="f-phone">{place}</b><small className="f-phone">{group.title}</small>
          </div>
          <form className="o-search" onSubmit={search} role="search">
            <Icon name="Search" size={16} />
            <input value={q} onChange={e => setQ(e.target.value)} placeholder={searchHint} aria-label="Search" list={listId} />
            <datalist id={listId}>{groups.flatMap(g => g.pages).map(p => <option key={p.href} value={p.label} />)}</datalist>
          </form>
          {actions}
        </header>
        <nav className="f-tabs" aria-label={`${group.title} pages`}>
          {group.pages.map(p => <L key={p.href} href={p.href} className={isOn(p.href) ? "on" : undefined} aria-current={isOn(p.href) ? "page" : undefined}>{p.label}</L>)}
        </nav>
        <main className="f-page">
          {account?.note && <p className="notice">{account.note}</p>}
          {children}
        </main>
      </div>
      <nav className="f-bottom" aria-label="Main pages">
        {bar.map(b => <L key={b.href} href={b.href} className={barOn(b) ? "on" : undefined}><Icon name={b.icon} size={22} /><span>{b.label}</span></L>)}
        <button type="button" onClick={() => setMenuOpen(true)} aria-expanded={menuOpen} aria-controls="site-menu" className={!bar.some(barOn) ? "on" : undefined}><Icon name="Menu" size={22} /><span>More</span></button>
      </nav>
    </div>
  );
}

/** The first page whose name or keywords match what someone typed in the search box. */
export function findPage(groups: FrameGroup[], text: string) {
  const t = text.trim().toLowerCase();
  const pages = groups.flatMap(g => g.pages);
  return pages.find(p => p.label.toLowerCase() === t) ?? pages.find(p => p.label.toLowerCase().includes(t)) ?? pages.find(p => p.keywords?.includes(t));
}
