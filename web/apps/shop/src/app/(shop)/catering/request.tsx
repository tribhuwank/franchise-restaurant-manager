"use client";
import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState, type FormEvent } from "react";
import { rupees, shop, type ShopOutlet, type ShopOutletSummary, type ShopRules } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

const ahead = (days: number) => { const d = new Date(); d.setDate(d.getDate() + days); return d.toISOString().slice(0, 10); };

/** Ask for catering: pick the outlet, date, guests and dishes; the outlet replies with a price on a private link. */
export default function CateringRequest() {
  const { t } = useShopT();
  const router = useRouter();
  const [outlets, setOutlets] = useState<ShopOutletSummary[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [outlet, setOutlet] = useState<ShopOutlet | null>(null);
  const [qty, setQty] = useState<Record<number, number>>({});
  const [form, setForm] = useState({ name: "", phone: "", email: "", company: "", eventDate: ahead(7), eventTime: "13:00", guests: "30", address: "", notes: "" });
  const [delivery, setDelivery] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [rules, setRules] = useState<ShopRules | null>(null);

  useEffect(() => { shop<ShopOutletSummary[]>("/outlets").then(l => { setOutlets(l); setOutletId(l.length === 1 ? l[0].id : null); }).catch(e => setError(e.message)); }, []);
  useEffect(() => { shop<ShopRules>("/rules").then(setRules).catch(() => setRules(null)); }, []);
  useEffect(() => { if (outletId !== null) shop<ShopOutlet>(`/outlets/${outletId}`).then(o => { setOutlet(o); setQty({}); }).catch(e => setError(e.message)); }, [outletId]);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setForm({ ...form, [k]: e.target.value });
  const lines = Object.entries(qty).filter(([, q]) => q > 0).map(([id, q]) => ({ menuItemId: Number(id), quantity: q }));
  const food = outlet ? lines.reduce((a, l) => a + (outlet.menu.find(m => m.id === l.menuItemId)?.price ?? 0) * l.quantity, 0) : 0;
  const cats = useMemo(() => outlet ? [...new Set(outlet.menu.map(m => m.category))] : [], [outlet]);
  const guests = Number(form.guests) || 0;

  async function send(e: FormEvent) {
    e.preventDefault();
    if (!outlet) return;
    setBusy(true); setError(null);
    try {
      const r = await shop<{ code: string }>("/catering", { method: "POST", body: { outletId: outlet.id, name: form.name, phone: form.phone, email: form.email || null,
        company: form.company || null, eventDate: form.eventDate, eventTime: form.eventTime || null, guests, delivery, address: delivery ? form.address : null, notes: form.notes || null, lines } });
      router.push(`/catering/${r.code}`);
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); setBusy(false); }
  }

  return (
    <>
      <h1>{t("Catering and bulk orders")}</h1>
      <p className="muted">{rules ? t("Office lunches, parties, weddings and puja: {guests} guests or more, at least {days} days ahead.", { guests: rules.cateringMinGuests, days: rules.cateringLeadDays }) : t("Office lunches, parties, weddings and puja.")} {t("Tell us what you'd like and we'll send a price on a private link, with any bulk discount.")} {rules && rules.cateringDepositPercent > 0 ? t("A {n}% deposit confirms the booking.", { n: rules.cateringDepositPercent }) : ""}</p>
      <form onSubmit={send}>
        <h2>{t("The event")}</h2>
        <label className="field">{t("Outlet")}
          <select required value={outletId ?? ""} onChange={e => setOutletId(Number(e.target.value))}>
              <option value="" disabled>{t("Choose an outlet")}</option>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}
          </select></label>
        <div className="two">
          <label className="field">{t("Date")}<input type="date" required min={ahead(rules?.cateringLeadDays ?? 0)} value={form.eventDate} onChange={set("eventDate")} /></label>
          <label className="field">{t("Time")}<input type="time" value={form.eventTime} onChange={set("eventTime")} /></label>
        </div>
        <label className="field">{t("Guests")}<input inputMode="numeric" required value={form.guests} onChange={e => setForm({ ...form, guests: e.target.value.replace(/\D/g, "") })} /></label>
        <div className="chips">
          <button type="button" className={`chip ${delivery ? "on" : ""}`} onClick={() => setDelivery(true)}>{t("🚚 Deliver to us")}</button>
          <button type="button" className={`chip ${!delivery ? "on" : ""}`} onClick={() => setDelivery(false)}>{t("🏪 We'll collect")}</button>
        </div>
        {delivery && <label className="field">{t("Delivery address")}<textarea rows={2} required value={form.address} onChange={set("address")} /></label>}

        <h2>{t("Food")}</h2>
        <p className="muted" style={{ fontSize: 14 }}>Portions of each dish. For {guests || "your"} guests, about one main and one side per person is usual.</p>
        {outlet && cats.map(cat => <div key={cat}>
          <h3 style={{ fontSize: 15, margin: "12px 0 6px" }}>{cat}</h3>
          {outlet.menu.filter(m => m.category === cat).map(m => (
            <div key={m.id} className="qty-row">
              <span>{m.name}<small className="muted"> · {rupees(m.price, outlet.currency)}</small></span>
              <input inputMode="numeric" aria-label={t("Portions of {name}", { name: m.name })} placeholder="0" value={qty[m.id] || ""}
                onChange={e => setQty({ ...qty, [m.id]: Number(e.target.value.replace(/\D/g, "")) || 0 })} />
              {guests > 0 && <button type="button" className="chip" onClick={() => setQty({ ...qty, [m.id]: guests })}>×{guests}</button>}
            </div>
          ))}
        </div>)}

        <h2>{t("You")}</h2>
        <label className="field">{t("Your name")}<input required value={form.name} onChange={set("name")} autoComplete="name" /></label>
        <label className="field">{t("Mobile number")}<input required inputMode="tel" value={form.phone} onChange={set("phone")} autoComplete="tel" /></label>
        <label className="field">{t("Email (optional)")}<input type="email" value={form.email} onChange={set("email")} /></label>
        <label className="field">{t("Company (optional, for the invoice)")}<input value={form.company} onChange={set("company")} /></label>
        <label className="field">{t("Anything else (allergies, spice level, setup)")}<textarea rows={3} value={form.notes} onChange={set("notes")} /></label>
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" style={{ width: "100%" }} disabled={busy || !outlet || lines.length === 0}>
          <span>{busy ? t("Sending…") : t("Ask for a price")}</span><span>{outlet && food ? t("about {amount}", { amount: rupees(food, outlet.currency) }) : ""}</span>
        </button>
        <p className="muted" style={{ fontSize: 13 }}>{outlet?.taxMode === "Exclusive" ? t("At menu prices, plus {tax}, before any bulk discount and delivery. Nothing is charged until you accept the price.", { tax: outlet.taxName }) : t("At menu prices, before any bulk discount and delivery. Nothing is charged until you accept the price.")}</p>
      </form>
    </>
  );
}
