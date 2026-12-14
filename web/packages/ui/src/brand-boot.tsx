"use client";
import { useEffect, useSyncExternalStore } from "react";
import { API_URL } from "./api";
import { BOOT_SCRIPT, cachedTheme, loadTheme, type BrandTheme } from "./brand";

/** Inline script for <head>: paints the remembered colours before the page shows. */
export function ThemeScript() {
  return <script dangerouslySetInnerHTML={{ __html: BOOT_SCRIPT }} />;
}

/** Fetches head office's theme once per page load and puts it on the page. */
export function ThemeBoot() {
  useEffect(() => { loadTheme(API_URL); }, []);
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

/** The brand mark: head office's uploaded logo if there is one, otherwise the NG emblem. */
export function BrandLogo({ className }: { className?: string }) {
  const t = useBrand();
  // eslint-disable-next-line @next/next/no-img-element
  return <img className={className} src={t?.logoUrl ?? "/emblem.png"} alt="" />;
}
