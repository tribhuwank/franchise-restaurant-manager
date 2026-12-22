"use client";
import { useEffect, useSyncExternalStore } from "react";
import { API_URL, MANY_RESTAURANTS } from "./api";
import { BOOT_SCRIPT, brandText, cachedTheme, emblem, loadTheme, MAIN_NAME, type BrandTheme } from "./brand";

/** Inline script for <head>: paints the remembered colours before the page shows. */
export function ThemeScript() {
  return <script dangerouslySetInnerHTML={{ __html: BOOT_SCRIPT }} />;
}

/** Fetches head office's theme once per page load and puts it on the page. */
export function ThemeBoot() {
  const name = useBrandName();
  useEffect(() => { loadTheme(API_URL); }, []);
  // Page titles are written into the pages when they're built. Next.js sets them again on every page change, so watch for that.
  useEffect(() => {
    if (!name || name === MAIN_NAME) return;
    const fix = () => { const t = brandText(document.title, name); if (t !== document.title) document.title = t; };
    fix();
    const seen = new MutationObserver(fix);
    seen.observe(document.head, { childList: true, subtree: true, characterData: true });
    return () => seen.disconnect();
  }, [name]);
  return null;
}

let snap: { raw: string | null; t: BrandTheme | null } = { raw: null, t: null };
function read(): BrandTheme | null {
  const raw = typeof localStorage === "undefined" ? null : localStorage.getItem("ng.theme");
  if (raw !== snap.raw) snap = { raw, t: cachedTheme() };
  return snap.t;
}
function listen(cb: () => void) {
  window.addEventListener("ng-theme", cb);
  return () => window.removeEventListener("ng-theme", cb);
}

/** The current theme, updated when it loads or when head office saves a new one in this tab. */
export function useBrand(): BrandTheme | null {
  return useSyncExternalStore(listen, read, () => null);
}

/** The restaurant's name. Empty for the moment before a server with several restaurants has said which one this is. */
export function useBrandName(): string {
  return useBrand()?.name ?? (MANY_RESTAURANTS ? "" : MAIN_NAME);
}
export function BrandName() {
  return <>{useBrandName()}</>;
}

/** The brand mark: head office's uploaded logo if there is one, otherwise the NG emblem or the restaurant's first letter. */
export function BrandLogo({ className }: { className?: string }) {
  const t = useBrand();
  // eslint-disable-next-line @next/next/no-img-element
  return <img className={className} src={t?.logoUrl ?? emblem(t)} alt="" />;
}
