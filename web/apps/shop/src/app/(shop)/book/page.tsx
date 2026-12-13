"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { shop, type ShopOutletSummary } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

const COUNTRY: Record<string, string> = { NP: "Nepal", IN: "India" };

/** Choose the restaurant to book a table at. */
export default function ChooseOutletToBook() {
  const { t } = useShopT();
  const [outlets, setOutlets] = useState<ShopOutletSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<ShopOutletSummary[]>("/outlets").then(setOutlets).catch(e => setError(e.message)); }, []);
  return (
    <>
      <h1>{t("Book a table")}</h1>
      <p className="muted">{t("Pick your Nepali Grains, then a day and time. We'll text you to confirm.")}</p>
      {error && <p className="err">{error}</p>}
      {!outlets && !error && <p className="muted">{t("Loading…")}</p>}
      {outlets && Object.keys(COUNTRY).filter(c => outlets.some(o => o.countryCode === c)).map(c => (
        <section key={c}>
          <h2>{t(COUNTRY[c] ?? c)}</h2>
          <div className="outlets">
            {outlets.filter(o => o.countryCode === c).map(o => (
              <Link key={o.id} href={`/book/${o.id}`} className="card outlet">
                <span><strong>{o.name}</strong><br /><span className="muted">{o.address ?? o.city}</span></span>
                <span className="tag">{t("Book")}</span>
              </Link>
            ))}
          </div>
        </section>
      ))}
    </>
  );
}
