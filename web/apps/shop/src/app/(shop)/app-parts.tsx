"use client";
import Link from "next/link";
import { useCallback, useEffect, useState } from "react";
import { BrandLogo } from "@ng/ui/brand-boot";
import { Icon } from "@ng/ui/icon";
import { install, useAppMode, useOnline, useOnReturn } from "@/lib/app-mode";
import { remembered, shop, type Track } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** Starts the worker that shows the offline page, and says so on the page when the internet drops. */
export function OfflineNote() {
  const { t } = useShopT();
  const online = useOnline();
  useEffect(() => { if (process.env.NODE_ENV === "production" && "serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {}); }, []);
  return online ? null : <p className="shop-offline" role="status">{t("No internet. Prices and orders on this page may have changed.")}</p>;
}

const HIDE_DAYS = 30;

/**
 * Offers to put the website on the home screen. Android gets an install button; an iPhone has no such button, so it gets the steps.
 * always: for the account page, where it stays findable after "Not now". steps false: only when there's a button to press.
 */
export function InstallCard({ always = false, steps = true }: { always?: boolean; steps?: boolean }) {
  const { t } = useShopT();
  const mode = useAppMode();
  const [hidden, setHidden] = useState(true);
  const [open, setOpen] = useState(always);
  // eslint-disable-next-line react-hooks/set-state-in-effect -- the saved choice only exists in the browser
  useEffect(() => { setHidden(!always && remembered.get<number>("install.hideUntil", 0) > Date.now()); }, [always]);
  const offered = mode === "prompt" || (steps && mode === "iphone") || (always && mode === "android");
  if (hidden || !offered) return null;
  const later = () => { remembered.set("install.hideUntil", Date.now() + HIDE_DAYS * 86_400_000); setHidden(true); };
  return (
    <section className="card install" aria-label={t("Get the Nepali Grains app")}>
      <BrandLogo />
      <div>
        <b>{t("Get the Nepali Grains app")}</b>
        <span className="muted">{t("Free, with nothing to download. It opens from an icon on your home screen.")}</span>
        {mode === "iphone" && open && <>
          <ol>
            <li>{t("Tap Share. If you don't see it, tap ••• first.")}</li>
            <li>{t("Scroll down and tap Add to Home Screen, then Add.")}</li>
          </ol>
          <span className="muted">{t("If you have an account, sign in again in the app.")}</span>
        </>}
        {mode === "android" && <ol><li>{t("Open your browser's menu.")}</li><li>{t("Tap Install app or Add to Home screen.")}</li></ol>}
        <div className="chips">
          {mode === "prompt" && <button className="chip on" onClick={() => { install().catch(() => {}); }}>{t("Install")}</button>}
          {mode === "iphone" && !open && <button className="chip on" onClick={() => setOpen(true)}>{t("Show me how")}</button>}
          {!always && <button className="chip" onClick={later}>{t("Not now")}</button>}
        </div>
      </div>
    </section>
  );
}

const RECENT_MS = 12 * 3_600_000;
const underWay = (o: Track) => o.status !== "Cancelled" && o.delivery?.status !== "Failed" && o.steps[o.steps.length - 1].at === null
  && !(o.status === "AwaitingPayment" && o.payment?.status === "Failed") && Date.now() - Date.parse(o.createdAt) < RECENT_MS;

/** Orders placed on this phone that are still under way. An app has no address bar to find the tracking page again, so it opens with them. */
export function OrdersUnderWay() {
  const { t } = useShopT();
  const [orders, setOrders] = useState<Track[]>([]);
  const load = useCallback(() => {
    const codes = remembered.get<string[]>("orders", []).slice(0, 3);
    if (codes.length === 0) return;
    // One that can't be read is left out: no status is better than an old one.
    Promise.all(codes.map(c => shop<Track>(`/track/${c}`).catch(() => null))).then(all => setOrders(all.filter((o): o is Track => o !== null && underWay(o))));
  }, []);
  useEffect(() => {
    load();
    const id = setInterval(() => { if (document.visibilityState === "visible") load(); }, 30_000);
    return () => clearInterval(id);
  }, [load]);
  useOnReturn(load);
  return orders.map(o => (
    <Link key={o.code} href={`/track/${o.code}`} className="card outlet under-way">
      <span><strong>{t("Order #{n}", { n: o.number })}</strong><br /><span className="muted">{o.outletName} · {o.status === "AwaitingPayment" ? t("Waiting for payment") : t(o.steps[o.step].label)}</span></span>
      <span className="chip on">{t("Track")}<Icon name="ChevronRight" size={18} /></span>
    </Link>
  ));
}
