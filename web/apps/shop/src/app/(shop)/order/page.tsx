"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { shop, type ShopOutletSummary } from "@/lib/shop";
import { MAIN_NAME } from "@ng/ui/brand";
import { useBrandName } from "@ng/ui/brand-boot";
import { useShopT } from "@/lib/shop-i18n";

const COUNTRY: Record<string, string> = { NP: "Nepal", IN: "India" };

/** Choose the restaurant to order from. */
export default function ChooseOutlet() {
  const { t } = useShopT();
  const own = useBrandName() === MAIN_NAME;
  const [outlets, setOutlets] = useState<ShopOutletSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<ShopOutletSummary[]>("/outlets").then(setOutlets).catch(e => setError(e.message)); }, []);

  return (
    <>
      <h1>{t("Order for delivery or pickup")}</h1>
      <p className="muted">{own ? t("Dhiro, marshi, kodo, phapar and dal bhat, cooked fresh. Pick your nearest Nepali Grains.") : t("Cooked fresh. Pick your nearest restaurant.")}</p>
      <p><Link href="/book" className="chip">{t("📅 Book a table instead")}</Link> <Link href="/gifts" className="chip">{t("🎁 Buy a gift card")}</Link> <Link href="/catering" className="chip">{t("🍱 Catering")}</Link> <Link href="/franchise" className="chip">{t("🤝 Own a franchise")}</Link> <Link href="/help" className="chip">{t("🙋 Something not right?")}</Link></p>
      {error && <p className="err">{error}</p>}
      {!outlets && !error && <p className="muted">{t("Loading…")}</p>}
      {outlets && Object.keys(COUNTRY).filter(c => outlets.some(o => o.countryCode === c)).map(c => (
        <section key={c}>
          <h2>{t(COUNTRY[c] ?? c)}</h2>
          <div className="outlets">
            {outlets.filter(o => o.countryCode === c).map(o => (
              <Link key={o.id} href={`/order/${o.id}`} className="card outlet">
                <span><strong>{o.name}</strong><br /><span className="muted">{o.address ?? o.city}</span></span>
                <span className={`tag ${o.open ? "ok" : "off"}`}>{o.open ? t("Open for orders") : t("Not taking orders")}</span>
              </Link>
            ))}
          </div>
        </section>
      ))}
    </>
  );
}
