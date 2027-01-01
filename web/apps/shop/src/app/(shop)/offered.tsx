"use client";
import Link from "next/link";
import type { ReactNode } from "react";
import { has, useAbout } from "@/lib/about";
import { useShopT } from "@/lib/shop-i18n";
import type { Part } from "@ng/ui/part-pages";
import { ComplaintPeople } from "./contacts";

/** Around pages that need a part the restaurant may not have (the server's Hosting/Parts.cs). Shows the page, or says that the restaurant doesn't offer it: an old link can still lead here. */
export function Offered({ need, children }: { need: Part; children: ReactNode }) {
  const { t } = useShopT();
  const { off, companies } = useAbout();
  if (has(off, need)) return children;
  if (!off) return <p className="muted">{t("Loading…")}</p>;
  return (
    <>
      <h1>{t("This isn't available here")}</h1>
      {need === "Regulars" && <><p>{t("Something not right?")}</p><ComplaintPeople companies={companies} /></>}
      <p><Link href="/order" className="chip">{t("Our restaurants")}</Link></p>
    </>
  );
}

/** The way to complain at the foot of each page: a form, or whom to call. */
export function ComplaintLink() {
  const { t } = useShopT();
  return <Link href={has(useAbout().off, "Regulars") ? "/help" : "/about"}>{t("Complaints")}</Link>;
}
