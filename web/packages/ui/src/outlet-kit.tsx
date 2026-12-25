"use client";
import { useCallback, useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { API_URL, call, SignedOut } from "./api";
import { Icon } from "./icon";

/** Small shared pieces for the outlet site's pages: money, times, loading, empty states, sheets and toasts. */

export const money = (n: number | null | undefined, cur: string) =>
  n == null ? "–" : `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(n).toLocaleString("en-IN")}`;
export const money2 = (n: number | null | undefined, cur: string) =>
  n == null ? "–" : `${cur === "NPR" ? "Rs" : "₹"} ${n.toLocaleString("en-IN", { minimumFractionDigits: 0, maximumFractionDigits: 2 })}`;
export const time = (iso: string) => new Date(iso).toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit" });
export const when = (iso: string) => new Date(iso).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
export const dayLabel = (iso: string) => new Date(iso).toLocaleDateString("en-IN", { weekday: "short", day: "numeric", month: "short" });
export const minsAgo = (iso: string) => Math.max(0, Math.round((Date.now() - Date.parse(iso)) / 60000));
/** The same colour for a dish everywhere, from its category. */
export const artFor = (category: string) => `art-${(Array.from(category).reduce((a, c) => a + c.charCodeAt(0), 0) % 6) + 1}`;
export const initials = (name: string) => name.split(/\s+/).filter(Boolean).map(w => w[0]).slice(0, 2).join("").toUpperCase();
/** A dish's photo filling its card or thumbnail, or its initials on the category's colour when there's no photo (or it can't load). */
export function DishArt({ dish, className, style, children }: { dish: { name: string; category: string; photoUrl?: string | null }; className: string; style?: CSSProperties; children?: ReactNode }) {
  const [broken, setBroken] = useState<string | null>(null);
  const src = dish.photoUrl && dish.photoUrl !== broken ? dish.photoUrl : null;
  return (
    <span className={`${className} dish-art ${artFor(dish.category)}`} style={{ color: "#fff", ...style }}>
      {/* eslint-disable-next-line @next/next/no-img-element -- served by the API, and the outlet site is a static export */}
      {src ? <img src={API_URL + src} alt="" loading="lazy" decoding="async" onError={() => setBroken(src)} /> : initials(dish.name)}
      {children}
    </span>
  );
}
export const errText = (e: unknown) => e instanceof Error ? e.message : String(e);

/** Loads a path, keeps it fresh every `every` ms if given, and hands back the data, a reload and any error. */
export function useLoad<T>(path: string | null, every?: number) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const reload = useCallback(() => {
    if (!path) return Promise.resolve();
    return call<T>(path).then(d => { setData(d); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(errText(e)); });
  }, [path]);
  useEffect(() => {
    reload();
    if (!every) return;
    const t = setInterval(reload, every);
    return () => clearInterval(t);
  }, [reload, every]);
  return { data, error, reload, setData };
}

/** A short message that fades after a few seconds, for "Saved" and the like. */
export function useToast() {
  const [toast, setToast] = useState<{ text: string; bad?: boolean } | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const show = useCallback((text: string, bad = false) => {
    setToast({ text, bad });
    if (timer.current) clearTimeout(timer.current);
    timer.current = setTimeout(() => setToast(null), bad ? 6000 : 3000);
  }, []);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) show(errText(e), true); }, [show]);
  const node = toast ? <div className={`o-toast${toast.bad ? " bad" : ""}`} role={toast.bad ? "alert" : "status"}>
    <Icon name={toast.bad ? "TriangleAlert" : "Check"} size={18} />{toast.text}</div> : null;
  return { show, fail, node };
}

/** What a page shows when there's nothing in a list yet, with the next step to take. */
export function Empty({ icon = "Inbox", title, children }: { icon?: string; title: string; children?: ReactNode }) {
  return (
    <div className="o-empty">
      <i><Icon name={icon} size={26} /></i>
      <b>{title}</b>
      {children && <p>{children}</p>}
    </div>
  );
}

export function Loading({ what = "Loading" }: { what?: string }) {
  return <div className="o-loading" aria-busy="true"><span /><span /><span /><em>{what}…</em></div>;
}

/** A panel that slides up on phones and sits centred on bigger screens. */
export function Sheet({ title, onClose, children, wide }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean }) {
  useEffect(() => {
    const k = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    window.addEventListener("keydown", k);
    return () => window.removeEventListener("keydown", k);
  }, [onClose]);
  // Drawn at the end of the page so nothing on the page can sit on top of it.
  return createPortal(
    <div className="o-sheet-wrap" onClick={onClose}>
      <div className={`o-sheet${wide ? " wide" : ""}`} role="dialog" aria-modal="true" aria-label={title} onClick={e => e.stopPropagation()}>
        <div className="o-sheet-head"><h2>{title}</h2><button type="button" className="o-icon-btn" onClick={onClose} aria-label="Close"><Icon name="X" /></button></div>
        <div className="o-sheet-body">{children}</div>
      </div>
    </div>,
    document.body,
  );
}

export { PageHead } from "./page-head";

/** Pill tabs, as in the reference designs. */
export function Tabs<T extends string>({ tabs, value, onChange, label, counts }: { tabs: readonly T[]; value: T; onChange: (t: T) => void; label: string; counts?: Partial<Record<T, number>> }) {
  return (
    <div className="o-tabs" role="tablist" aria-label={label}>
      {tabs.map(t => (
        <button key={t} type="button" role="tab" aria-selected={value === t} onClick={() => onChange(t)}>
          {t}{counts?.[t] ? <span className="o-count">{counts[t]}</span> : null}
        </button>
      ))}
    </div>
  );
}

export function Pill({ tone, children }: { tone: "ok" | "warn" | "bad" | "info" | "mute"; children: ReactNode }) {
  return <span className={`o-pill ${tone}`}>{children}</span>;
}

/** An on/off switch with its label. */
export function Toggle({ on, onChange, label, help, disabled }: { on: boolean; onChange: (on: boolean) => void; label: string; help?: string; disabled?: boolean }) {
  return (
    <label className="o-toggle">
      <span><b>{label}</b>{help && <small>{help}</small>}</span>
      <input type="checkbox" role="switch" checked={on} disabled={disabled} onChange={e => onChange(e.target.checked)} />
      <i aria-hidden />
    </label>
  );
}
