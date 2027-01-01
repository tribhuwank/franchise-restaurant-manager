"use client";
import Link from "next/link";
import { BrandName } from "@ng/ui/brand-boot";
import { has, useAbout } from "@/lib/about";
import { ComplaintPeople } from "../contacts";

/** Terms of ordering. A draft in plain words: have a lawyer check it before going live. What it promises has to match what the app does (see docs/CUSTOMER-RULES.md). */
export default function TermsPage() {
  const { companies, refundDays, loaded, off } = useAbout();
  const nepal = !loaded || companies.some(c => c.countryCode === "NP"), india = !loaded || companies.some(c => c.countryCode === "IN");
  return (
    <>
      <h1>Terms</h1>
      <p className="muted"><BrandName /> · draft, last updated 25 December 2026</p>
      <div className="card">
        <h2>Who sells to you</h2>
        <p>You buy from the restaurant you choose. Its name, address, tax number and food licence are on the <Link href="/about">Who we are</Link> page. The restaurant cooks the food, brings it to you and gives you the bill.</p>
        <h2>Prices</h2>
        <p>Before you order you see the price of each dish, the delivery charge, the tax and the total. We add nothing to that total. A tip is your choice, and the rider gets all of it.</p>
        <h2>When your order is accepted</h2>
        <p>If you pay online, the kitchen gets your order when the payment is confirmed. If you pay cash, it gets the order straight away. If the restaurant can&apos;t make it, we cancel it and give your money back.</p>
        <h2>Delivery and pickup</h2>
        <p>Each delivery area shows about how long delivery takes. Your order page shows the time we expect, and says so if we are running late. Food is fresh: please be there to take it, and eat it soon.</p>
        <h2>Cancelling</h2>
        <p>You can cancel on your order page until you have paid, or, for a cash order, until the kitchen starts cooking. After that, call the restaurant. Cancelling is free.</p>
        <h2>Wrong, missing or bad food</h2>
        <p>If what you got isn&apos;t what you ordered, something is missing, or the food isn&apos;t right, tell us on your order page or call the restaurant, the same day if you can. You can ask for a replacement or your money back. Food is not returned once you have eaten it.</p>
        <h2>Refunds</h2>
        <p>When an order is cancelled, or we agree that you get your money back, we send it within {refundDays} days, to the place you paid from where we can. For a whole order you get back everything you paid, with the tax and the delivery charge. Your order page shows how far the refund has got. Your bank or wallet may take a few more days to show it.</p>
        <h2>Allergies</h2>
        <p>We show the allergens a restaurant has listed for a dish. If none are listed, that is not a promise that there are none, and all food is made in one kitchen. If you have an allergy, call the restaurant before you order.</p>
        {has(off, "Regulars") && <><h2>Wallet, points and gift cards</h2>
        <p>Money in the wallet, points and gift cards can only be spent at our restaurants. The rules for each are shown where you buy or use it.</p>
        <h2>Ratings</h2>
        <p>Only people who ordered can rate an order. We don&apos;t write or pay for ratings.</p></>}
        <h2>Complaints</h2>
        {has(off, "Regulars") ? <p><Link href="/help">Make a complaint</Link> and you get a page of its own where you can follow it and write to us. We confirm it within 48 hours and settle it within a month at the latest; most take a few days. If you aren&apos;t happy with the answer, contact:</p> : <p>We confirm a complaint within 48 hours and settle it within a month at the latest. Contact:</p>}
        <ComplaintPeople companies={companies} />
        {nepal && <p>In Nepal you can then go to the Department of Commerce, Supplies and Consumer Protection.</p>}
        {india && <p>In India you can then call the National Consumer Helpline on 1915, or go to your consumer commission.</p>}
        <h2>The law</h2>
        <p>The law of the country the restaurant is in applies. Nothing here takes away a right the law gives you.</p>
      </div>
      <p className="muted"><Link href="/privacy">How we use your details</Link></p>
    </>
  );
}
