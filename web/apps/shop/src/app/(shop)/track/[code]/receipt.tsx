"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { rupees, type Track } from "@/lib/shop";
import { dateLocale, useShopT } from "@/lib/shop-i18n";

/** What was bought, from whom and how it was paid, to keep or print. The tax invoice is a separate paper the restaurant makes. */
export function OrderReceipt({ t }: { t: Track }) {
  const { t: tr, lang } = useShopT();
  if (!t.seller) return null;
  const money = (n: number) => rupees(n, t.currency);
  const when = (s: string) => new Date(s).toLocaleString(dateLocale(lang), { day: "numeric", month: "short", year: "numeric", hour: "numeric", minute: "2-digit" });
  const facts = [t.seller.taxNumber && `${t.seller.taxLabel} ${t.seller.taxNumber}`, t.seller.foodLicence && `${t.currency === "INR" ? "FSSAI" : tr("Food licence")} ${t.seller.foodLicence}`].filter(Boolean);
  return (
    <details className="card receipt">
      <summary>{tr("Order receipt")}</summary>
      <div className="rows">
        <b><BrandName /></b>
        <span>{t.seller.name}{t.seller.address ? `, ${t.seller.address}` : ""}</span>
        {facts.length > 0 && <span className="muted">{facts.join(" · ")}</span>}
        <span className="muted">{tr("Order #{n}", { n: t.number })} · {when(t.createdAt)}</span>
        {t.lines.map(l => <div key={l.menuItemId} className="row"><span>{l.quantity} × {l.name}</span><span>{money(l.unitPrice * l.quantity)}</span></div>)}
        {t.deliveryFee > 0 && <div className="row"><span>{tr("Delivery charge")}</span><span>{money(t.deliveryFee)}</span></div>}
        <div className="row"><span>{t.currency === "INR" ? tr("Tax") : tr("Tax, in the price")}</span><span>{money(t.tax)}</span></div>
        {t.tip > 0 && <div className="row"><span>{tr("Tip for the rider")}</span><span>{money(t.tip)}</span></div>}
        <div className="row total"><span>{tr("Total")}</span><span>{money(t.total + t.tip)}</span></div>
        <span className="muted">{tr(t.paymentMethod)}{/* A cash order counts as paid in the books from the start, before the customer has handed anything over. */}
          {t.paymentMethod !== "Cash" && t.payment?.paidAt && t.payment.status === "Paid" ? ` · ${tr("paid")} ${when(t.payment.paidAt)}` : ""}</span>
        {t.payment?.reference && <span className="muted">{tr("Payment number: {ref}", { ref: t.payment.reference })}</span>}
        <span className="muted">{tr("This is not a tax invoice. Ask the restaurant if you need one.")}</span>
        <button type="button" className="chip no-print" onClick={() => window.print()}>{tr("Print or save")}</button>
      </div>
    </details>
  );
}
