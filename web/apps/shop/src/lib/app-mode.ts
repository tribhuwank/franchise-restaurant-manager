"use client";
import { useEffect, useRef, useSyncExternalStore } from "react";

// Opening the website like an app: what this phone can do, and keeping a page fresh when the customer comes back to it.

/** Chrome's "you can install this" event. It can come before React has started, so an inline script (keep-prompt.ts) puts it aside. */
type InstallPrompt = Event & { prompt: () => Promise<{ outcome: "accepted" | "dismissed" }> };
declare global { interface Window { ngInstall?: InstallPrompt | null } }

export type AppMode = "app" | "prompt" | "iphone" | "android" | "none";

/**
 * app: already open from the home screen. prompt: this browser has its own install window. iphone and android: only by hand,
 * from the browser's menu. none: nothing to offer (a computer, or a page opened inside Facebook, Instagram and the like).
 */
export function appMode(b: { standalone: boolean; prompt: boolean; ua: string; touch: number }): AppMode {
  if (b.standalone) return "app";
  if (b.prompt) return "prompt";
  if (/FBAN|FBAV|FB_IAB|Instagram|Line\/|MicroMessenger|TikTok|musical_ly|Snapchat|; wv\)/i.test(b.ua)) return "none";
  // An iPad says it's a Mac, but a Mac has no touch screen.
  if (/iPhone|iPad|iPod/.test(b.ua) || (/Macintosh/.test(b.ua) && b.touch > 1)) return "iphone";
  return /Android/.test(b.ua) ? "android" : "none";
}

const readMode = () => appMode({
  standalone: window.matchMedia("(display-mode: standalone)").matches || (navigator as { standalone?: boolean }).standalone === true,
  prompt: !!window.ngInstall, ua: navigator.userAgent, touch: navigator.maxTouchPoints,
});
function onInstall(cb: () => void) {
  window.addEventListener("ng-install", cb);
  return () => window.removeEventListener("ng-install", cb);
}
export const useAppMode = (): AppMode => useSyncExternalStore(onInstall, readMode, () => "none");

/** Opens the browser's own install window. The browser allows each event to be used once. */
export async function install() {
  const p = window.ngInstall;
  if (!p) return;
  await p.prompt();
  window.ngInstall = null;
  window.dispatchEvent(new Event("ng-install"));
}

function onNetwork(cb: () => void) {
  window.addEventListener("online", cb); window.addEventListener("offline", cb);
  return () => { window.removeEventListener("online", cb); window.removeEventListener("offline", cb); };
}
export const useOnline = () => useSyncExternalStore(onNetwork, () => navigator.onLine, () => true);

/** Runs when the customer comes back to the page or the internet returns. An app on a phone stays open for days, so what it shows must be asked for again. */
export function useOnReturn(run: () => void) {
  const latest = useRef(run);
  useEffect(() => { latest.current = run; });
  useEffect(() => {
    const seen = () => { if (document.visibilityState === "visible") latest.current(); };
    const shown = (e: PageTransitionEvent) => { if (e.persisted) latest.current(); };
    document.addEventListener("visibilitychange", seen);
    window.addEventListener("pageshow", shown);
    window.addEventListener("online", seen);
    return () => { document.removeEventListener("visibilitychange", seen); window.removeEventListener("pageshow", shown); window.removeEventListener("online", seen); };
  }, []);
}
