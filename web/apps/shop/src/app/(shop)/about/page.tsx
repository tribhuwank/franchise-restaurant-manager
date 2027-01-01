"use client";
import Link from "next/link";
import { BrandName } from "@ng/ui/brand-boot";
import { has, useAbout } from "@/lib/about";
import { useShopT } from "@/lib/shop-i18n";
import { ComplaintPeople, Fact, Mail, Tel } from "../contacts";

/** Who a customer is dealing with. Nepal's E-Commerce Act 2081 (section 4) and India's E-Commerce Rules 2020 (rule 4) list what has to be here. */
export default function AboutPage() {
  const { t } = useShopT();
  const { companies, loaded, off } = useAbout();
  return (
    <>
      <h1>{t("Who we are")}</h1>
      <p className="muted"><BrandName /></p>
      {!loaded && <p className="muted">{t("Loading…")}</p>}
      {companies.map(c => (
        <section key={c.countryCode} className="card">
          <h2>{t(c.countryCode === "NP" ? "Nepal" : "India")}</h2>
          <div className="rows about-facts">
            <Fact label={t("Company")}>{c.name}</Fact>
            <Fact label={t("Registered office")}>{c.address}</Fact>
            <Fact label={t("Registration")}>{c.registration}</Fact>
            <Fact label={c.taxLabel}>{c.taxNumber}</Fact>
            <Fact label={t("E-commerce listing number")}>{c.ecommerceListing}</Fact>
            <Fact label={t("Customer care")}>{c.supportPhone && <Tel n={c.supportPhone} />}</Fact>
            <Fact label={t("Email")}>{c.supportEmail && <Mail a={c.supportEmail} />}</Fact>
          </div>
          <h3>{t("Our restaurants")}</h3>
          <p className="muted">{t("The restaurant you order from sells you the food and gives you the bill.")}</p>
          {c.outlets.map(o => (
            <div key={o.id} className="rows about-facts">
              <b>{o.name}, {o.city}</b>
              <Fact label={t("Seller")}>{o.seller.name !== o.name && o.seller.name}</Fact>
              <Fact label={t("Address")}>{o.seller.address}</Fact>
              <Fact label={o.seller.taxLabel}>{o.seller.taxNumber}</Fact>
              <Fact label={c.countryCode === "IN" ? "FSSAI" : t("Food licence")}>{o.seller.foodLicence}</Fact>
              <Fact label={t("Phone")}>{o.seller.phone && <Tel n={o.seller.phone} />}</Fact>
            </div>
          ))}
        </section>
      ))}
      <section className="card">
        <h2>{t("Complaints")}</h2>
        {has(off, "Regulars") && <><p>{t("Tell us what went wrong and follow our answer online.")} <Link href="/help">{t("Make a complaint")}</Link></p>
        <p>{t("Not happy with the answer? Contact:")}</p></>}
        <ComplaintPeople companies={companies} />
      </section>
      <p className="muted"><Link href="/terms">{t("Terms")}</Link> · <Link href="/privacy">{t("Privacy")}</Link></p>
    </>
  );
}
