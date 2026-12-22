"use client";
import Link from "next/link";
import { useEffect, useState } from "react";
import { shop, type ShopHotel } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** Choose the hotel to stay at, or to book a trip, a hall or a service with. */
export default function ChooseHotel() {
  const { t } = useShopT();
  const [hotels, setHotels] = useState<ShopHotel[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<ShopHotel[]>("/hotels").then(setHotels).catch(e => setError(e.message)); }, []);
  return (
    <>
      <h1>{t("Stay with us")}</h1>
      <p className="muted">{t("Rooms, trips, event halls and more. Pick a hotel.")}</p>
      {error && <p className="err">{error}</p>}
      {!hotels && !error && <p className="muted">{t("Loading…")}</p>}
      {hotels?.length === 0 && <p className="card">{t("No hotel takes online bookings yet. Please call us.")}</p>}
      <div className="outlets">{hotels?.map(h => (
        <Link key={h.id} href={`/hotel/${h.id}`} className="card outlet"><span><strong>{h.name}</strong><br /><span className="muted">{h.city}</span></span><span className="tag">{t("Book")}</span></Link>))}</div>
    </>
  );
}
