"use client";
import { useParams } from "next/navigation";
import { useState } from "react";
import { shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** The stop link at the end of every offer text. Asks once, so a link preview can't turn offers off by itself. */
export default function StopPage() {
  const { t } = useShopT();
  const { token } = useParams<{ token: string }>();
  const [done, setDone] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const stop = () => shop<{ phone: string }>(`/stop/${token}`, { method: "POST" }).then(r => setDone(r.phone)).catch(e => setError(e.message));
  if (done) return <><h1>{t("You won't get offers by text any more")}</h1><p className="muted">{t("Stopped for {name}. You still earn and spend points as usual.", { name: done })}</p></>;
  return (
    <>
      <h1>{t("Stop offers by text?")}</h1>
      <p className="muted">{t("Nepali Grains won't send you offer texts again. Your points stay as they are.")}</p>
      {error && <p className="err">{t("This link doesn't work any more.")}</p>}
      <button className="go" onClick={stop}>{t("Stop offer texts")}</button>
    </>
  );
}
