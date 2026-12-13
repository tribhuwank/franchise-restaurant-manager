"use client";
import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState, type FormEvent } from "react";
import { rupees, shop, type ShopOutlet, type ShopOutletSummary, type ShopRules } from "@/lib/shop";

const ahead = (days: number) => { const d = new Date(); d.setDate(d.getDate() + days); return d.toISOString().slice(0, 10); };

/** Ask for catering: pick the outlet, date, guests and dishes; the outlet replies with a price on a private link. */
export default function CateringRequest() {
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

  useEffect(() => { shop<ShopOutletSummary[]>("/outlets").then(l => { setOutlets(l); setOutletId(l[0]?.id ?? null); }).catch(e => setError(e.message)); }, []);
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
      <h1>Catering and bulk orders</h1>
      <p className="muted">Office lunches, parties, weddings and puja{rules ? `: ${rules.cateringMinGuests} guests or more, at least ${rules.cateringLeadDays} days ahead` : ""}. Tell us what you&apos;d like and we&apos;ll send a price on a private link, with any bulk discount. {rules && rules.cateringDepositPercent > 0 ? `A ${rules.cateringDepositPercent}% deposit confirms the booking.` : ""}</p>
      <form onSubmit={send}>
        <h2>The event</h2>
        <label className="field">Outlet
          <select value={outletId ?? ""} onChange={e => setOutletId(Number(e.target.value))}>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}
          </select></label>
        <div className="two">
          <label className="field">Date<input type="date" required min={ahead(rules?.cateringLeadDays ?? 0)} value={form.eventDate} onChange={set("eventDate")} /></label>
          <label className="field">Time<input type="time" value={form.eventTime} onChange={set("eventTime")} /></label>
        </div>
        <label className="field">Guests<input inputMode="numeric" required value={form.guests} onChange={e => setForm({ ...form, guests: e.target.value.replace(/\D/g, "") })} /></label>
        <div className="chips">
          <button type="button" className={`chip ${delivery ? "on" : ""}`} onClick={() => setDelivery(true)}>🚚 Deliver to us</button>
          <button type="button" className={`chip ${!delivery ? "on" : ""}`} onClick={() => setDelivery(false)}>🏪 We&apos;ll collect</button>
        </div>
        {delivery && <label className="field">Delivery address<textarea rows={2} required value={form.address} onChange={set("address")} /></label>}

        <h2>Food</h2>
        <p className="muted" style={{ fontSize: 14 }}>Portions of each dish. For {guests || "your"} guests, about one main and one side per person is usual.</p>
        {outlet && cats.map(cat => <div key={cat}>
          <h3 style={{ fontSize: 15, margin: "12px 0 6px" }}>{cat}</h3>
          {outlet.menu.filter(m => m.category === cat).map(m => (
            <div key={m.id} className="qty-row">
              <span>{m.name}<small className="muted"> · {rupees(m.price, outlet.currency)}</small></span>
              <input inputMode="numeric" aria-label={`Portions of ${m.name}`} placeholder="0" value={qty[m.id] || ""}
                onChange={e => setQty({ ...qty, [m.id]: Number(e.target.value.replace(/\D/g, "")) || 0 })} />
              {guests > 0 && <button type="button" className="chip" onClick={() => setQty({ ...qty, [m.id]: guests })}>×{guests}</button>}
            </div>
          ))}
        </div>)}

        <h2>You</h2>
        <label className="field">Your name<input required value={form.name} onChange={set("name")} autoComplete="name" /></label>
        <label className="field">Mobile number<input required inputMode="tel" value={form.phone} onChange={set("phone")} autoComplete="tel" /></label>
        <label className="field">Email (optional)<input type="email" value={form.email} onChange={set("email")} /></label>
        <label className="field">Company (optional, for the invoice)<input value={form.company} onChange={set("company")} /></label>
        <label className="field">Anything else (allergies, spice level, setup)<textarea rows={3} value={form.notes} onChange={set("notes")} /></label>
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" style={{ width: "100%" }} disabled={busy || !outlet || lines.length === 0}>
          <span>{busy ? "Sending…" : "Ask for a price"}</span><span>{outlet && food ? `about ${rupees(food, outlet.currency)}` : ""}</span>
        </button>
        <p className="muted" style={{ fontSize: 13 }}>At menu prices{outlet?.taxMode === "Exclusive" ? `, plus ${outlet.taxName}` : ""}, before any bulk discount and delivery. Nothing is charged until you accept the price.</p>
      </form>
    </>
  );
}
