"use client";
import type { ReactNode } from "react";
import type { Company } from "@/lib/about";
import { useShopT } from "@/lib/shop-i18n";

export const Tel = ({ n }: { n: string }) => <a href={`tel:${n.replace(/[^\d+]/g, "")}`}>{n}</a>;
export const Mail = ({ a }: { a: string }) => <a href={`mailto:${a}`}>{a}</a>;

/** One line of a list of details, or nothing when it isn't known. */
export function Fact({ label, children }: { label: string; children: ReactNode }) {
  return children ? <div className="row"><span className="muted">{label}</span><span>{children}</span></div> : null;
}

/** The person who handles complaints and questions about personal data, for each country that has one filled in. */
export function ComplaintPeople({ companies }: { companies: Company[] }) {
  const { t } = useShopT();
  const known = companies.filter(c => c.grievanceName || c.grievancePhone || c.grievanceEmail);
  if (known.length === 0) return <p>{t("Call the restaurant you ordered from and ask for the manager.")}</p>;
  return <>{known.map(c => (
    <div key={c.countryCode} className="rows about-facts">
      {companies.length > 1 && <b>{t(c.countryCode === "NP" ? "Nepal" : "India")}</b>}
      <Fact label={t("Name")}>{c.grievanceName}</Fact>
      <Fact label={t("Phone")}>{c.grievancePhone && <Tel n={c.grievancePhone} />}</Fact>
      <Fact label={t("Email")}>{c.grievanceEmail && <Mail a={c.grievanceEmail} />}</Fact>
    </div>
  ))}</>;
}
