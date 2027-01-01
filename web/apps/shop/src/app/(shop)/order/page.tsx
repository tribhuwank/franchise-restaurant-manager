"use client";
import Link from "next/link";
import { useCallback, useEffect, useState } from "react";
import { InstallCard, OrdersUnderWay } from "../app-parts";
import { has, useAbout } from "@/lib/about";
import { useOnReturn } from "@/lib/app-mode";
import { shop, type ShopHotel, type ShopOutletSummary } from "@/lib/shop";
import { MAIN_NAME } from "@ng/ui/brand";
import { useBrandName } from "@ng/ui/brand-boot";
import { useShopT } from "@/lib/shop-i18n";
import { Icon } from "@ng/ui/icon";
import type { Part } from "@ng/ui/part-pages";

const COUNTRY: Record<string, string> = { NP: "Nepal", IN: "India" };

const LINKS: { href: string; label: string; icon: string; part?: Part }[] = [
  { href: "/book", label: "Book a table instead", icon: "CalendarDays" },
  { href: "/gifts", label: "Buy a gift card", icon: "Gift", part: "Regulars" },
  { href: "/catering", label: "Catering", icon: "Soup", part: "Online" },
  { href: "/own-a-franchise", label: "Own a franchise", icon: "Handshake", part: "Franchise" },
  { href: "/help", label: "Something not right?", icon: "LifeBuoy", part: "Regulars" },
];

/** Choose the restaurant to order from. */
export default function ChooseOutlet() {
  const { t } = useShopT();
  const { off } = useAbout(), rooms = has(off, "Hotel"), menuOnly = !!off && !has(off, "Online");
  const own = useBrandName() === MAIN_NAME;
  const [outlets, setOutlets] = useState<ShopOutletSummary[] | null>(null);
  const [hotels, setHotels] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => { shop<ShopOutletSummary[]>("/outlets").then(o => { setOutlets(o); setError(null); }).catch(e => setError(e.message)); }, []);
  useEffect(load, [load]);
  useOnReturn(load);
  // The link to the hotels only shows when one takes bookings.
  useEffect(() => { if (rooms) shop<ShopHotel[]>("/hotels").then(h => setHotels(h.length > 0)).catch(() => {}); }, [rooms]);

  return (
    <>
      <OrdersUnderWay />
      <h1>{menuOnly ? t("Our restaurants") : t("Order for delivery or pickup")}</h1>
      <p className="muted">{menuOnly ? t("Look at the menu and book a table.") : own ? t("Dhiro, marshi, kodo, phapar and dal bhat, cooked fresh. Pick your nearest Nepali Grains.") : t("Cooked fresh. Pick your nearest restaurant.")}</p>
      <nav className="shop-links" aria-label={t("More from Nepali Grains")}>
        {hotels && <Link href="/hotel"><Icon name="BedDouble" size={20} />{t("Stay with us")}</Link>}
        {LINKS.filter(l => !l.part || has(off, l.part)).map(l => <Link key={l.href} href={l.href}><Icon name={l.icon} size={20} />{menuOnly && l.href === "/book" ? t("Book a table") : t(l.label)}</Link>)}
      </nav>
      <InstallCard />
      {error && <p className="err">{error}</p>}
      {!outlets && !error && <p className="muted">{t("Loading…")}</p>}
      {outlets && Object.keys(COUNTRY).filter(c => outlets.some(o => o.countryCode === c)).map(c => (
        <section key={c}>
          <h2>{t(COUNTRY[c] ?? c)}</h2>
          <div className="outlets">
            {outlets.filter(o => o.countryCode === c).map(o => (
              <Link key={o.id} href={`/order/${o.id}`} className="card outlet">
                <span><strong>{o.name}</strong><br /><span className="muted">{o.address ?? o.city}{!menuOnly && o.orderHours && <><br />{t("Online orders {from} to {to}", { from: o.orderHours.slice(0, 5), to: o.orderHours.slice(6) })}</>}</span></span>
                {!menuOnly && <span className={`tag ${o.open ? "ok" : "off"}`}>{o.open ? t("Open for orders") : t("Not taking orders")}</span>}
              </Link>
            ))}
          </div>
        </section>
      ))}
    </>
  );
}
