"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

type GuestWait = { outlet: string; name: string; partySize: number; status: string; position: number; quoteMinutes: number; addedAt: string };

/** A walk-in's place in line, from the link in their text. Refreshes itself. */
export default function WaitPage() {
  const { t } = useShopT();
  const { code } = useParams<{ code: string }>();
  const [w, setW] = useState<GuestWait | null>(null);
  const [now, setNow] = useState(0);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    const load = () => shop<GuestWait>(`/wait/${code}`).then(x => { setW(x); setNow(Date.now()); setError(null); }).catch(e => setError(e.message));
    load();
    const id = setInterval(load, 20_000);
    return () => clearInterval(id);
  }, [code]);

  if (!w) return error ? <><h1>{t("Not found")}</h1><p className="muted">{t("Please ask at the front desk.")}</p></> : <p className="muted">{t("Loading…")}</p>;
  const left = Math.max(0, Math.round(w.quoteMinutes - (now - Date.parse(w.addedAt)) / 60000));
  return (
    <>
      <h1>{w.status === "Notified" ? t("Your table is ready!") : w.status === "Seated" ? t("Enjoy your meal") : w.status === "Left" ? t("You've left the list") : t("You're on the list")}</h1>
      <div className="card rows">
        <span>{w.name}, party of {w.partySize}</span>
        <span className="muted"><BrandName /> {w.outlet}</span>
        {w.status === "Waiting" && <>
          <span className="big">{w.position === 1 ? t("You're next") : w.position === 2 ? t("1 party ahead of you") : t("{n} parties ahead of you", { n: w.position - 1 })}</span>
          <span className="muted">{left === 1 ? t("About 1 more minute") : left > 0 ? t("About {n} more minutes", { n: left }) : t("Any minute now")}</span>
        </>}
        {w.status === "Notified" && <span className="big">{t("Please come to the front desk.")}</span>}
      </div>
      <p className="muted">{t("This page updates by itself.")}</p>
    </>
  );
}
