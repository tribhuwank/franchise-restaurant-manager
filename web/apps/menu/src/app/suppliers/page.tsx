"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Ingredient = { id: number; name: string; unit: string };
type Supplier = {
  id: number; name: string; countryCode: "NP" | "IN"; currency: string; contact: string | null; phone: string | null; email: string | null;
  leadDays: number; active: boolean; prices: { ingredientId: number; ingredient: string; unit: string; unitPrice: number }[];
};
type Form = { id: number | null; name: string; countryCode: "NP" | "IN"; contact: string; phone: string; email: string; leadDays: string; active: boolean; prices: Record<number, string> };

const blank: Form = { id: null, name: "", countryCode: "NP", contact: "", phone: "", email: "", leadDays: "1", active: true, prices: {} };
const sym = (cc: string) => (cc === "NP" ? "Rs" : "₹");

/** Suppliers per country and what they charge. Outlet managers pick from these when ordering stock; waste is costed at the lowest price. */
export default function SuppliersPage() {
  const [suppliers, setSuppliers] = useState<Supplier[]>([]);
  const [ingredients, setIngredients] = useState<Ingredient[]>([]);
  const [form, setForm] = useState<Form>(blank);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => {
    call<Supplier[]>("/api/suppliers").then(setSuppliers).catch(fail);
    call<Ingredient[]>("/api/ingredients").then(setIngredients).catch(fail);
  }, []);
  useEffect(load, [load]);

  const edit = (s: Supplier) => setForm({
    id: s.id, name: s.name, countryCode: s.countryCode, contact: s.contact ?? "", phone: s.phone ?? "", email: s.email ?? "",
    leadDays: String(s.leadDays), active: s.active, prices: Object.fromEntries(s.prices.map(p => [p.ingredientId, String(p.unitPrice)])),
  });

  async function save(e: FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      const body = JSON.stringify({
        name: form.name, countryCode: form.countryCode, contact: form.contact, phone: form.phone, email: form.email,
        leadDays: Number(form.leadDays), active: form.active,
        prices: Object.entries(form.prices).filter(([, v]) => v.trim() !== "").map(([k, v]) => ({ ingredientId: Number(k), unitPrice: Number(v) })),
      });
      await call(form.id ? `/api/suppliers/${form.id}` : "/api/suppliers", { method: form.id ? "PUT" : "POST", body });
      setMsg(`${form.name.trim()} saved. Orders already placed keep their price.`);
      setForm(blank);
      load();
    } catch (e) { fail(e); }
  }

  // Lowest price per ingredient and country, to show which supplier is cheapest.
  const lowest = (cc: string, id: number) => Math.min(...suppliers.filter(s => s.active && s.countryCode === cc)
    .flatMap(s => s.prices.filter(p => p.ingredientId === id).map(p => p.unitPrice)));

  return (
    <>
      <PageHead title="Suppliers" sub="Who you buy from, and at what price."
        help={<>Each supplier serves one country and prices in its currency. Managers choose a supplier when they order stock to par, and thrown-away stock is costed at the lowest active price.</>} />
      {msg && <p>{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Supplier</th><th>Country</th><th>Phone</th><th className="num">Delivery</th><th>Sells</th><th></th></tr></thead>
          <tbody>
            {suppliers.map(s => (
              <tr key={s.id} style={{ opacity: s.active ? 1 : 0.5 }}>
                <td style={{ minWidth: 170 }}><b>{s.name}</b>{s.contact ? <><br /><span className="sub">{s.contact}</span></> : null}</td>
                <td>{s.countryCode}</td>
                <td>{s.phone ?? "—"}</td>
                <td className="num">{s.leadDays === 0 ? "Same day" : s.leadDays === 1 ? "Next day" : `${s.leadDays} days`}</td>
                <td style={{ maxWidth: 480 }}>{s.prices.map(p => (
                  <span key={p.ingredientId} style={{ marginRight: 12, whiteSpace: "nowrap", display: "inline-block" }}>
                    {p.ingredient} {sym(s.countryCode)} {p.unitPrice}/{p.unit}{s.active && p.unitPrice === lowest(s.countryCode, p.ingredientId) ? " ✓" : ""}
                  </span>))}</td>
                <td><button onClick={() => edit(s)}>Edit</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="sub">✓ marks the lowest price in that country.</p>

      <h2>{form.id ? `Edit ${form.name}` : "Add a supplier"}</h2>
      <form onSubmit={save}>
        <div className="filters">
          <label>Name<input style={{ width: 220 }} value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required maxLength={80} /></label>
          <label>Country<select value={form.countryCode} disabled={form.id !== null} onChange={e => setForm({ ...form, countryCode: e.target.value as Form["countryCode"] })}>
            <option value="NP">Nepal (NPR)</option><option value="IN">India (INR)</option></select></label>
          <label>Contact person<input style={{ width: 180 }} value={form.contact} onChange={e => setForm({ ...form, contact: e.target.value })} maxLength={80} /></label>
          <label>Phone<input style={{ width: 150 }} value={form.phone} onChange={e => setForm({ ...form, phone: e.target.value })} maxLength={20} /></label>
          <label>Email<input style={{ width: 220 }} type="email" value={form.email} onChange={e => setForm({ ...form, email: e.target.value })} maxLength={120} /></label>
          <label>Days to deliver<input type="number" min={0} max={60} value={form.leadDays} onChange={e => setForm({ ...form, leadDays: e.target.value })} /></label>
          <label>In use<input type="checkbox" checked={form.active} onChange={e => setForm({ ...form, active: e.target.checked })} style={{ width: 20, minHeight: 20 }} /></label>
        </div>
        <p className="sub">Price per unit in {form.countryCode === "NP" ? "Nepali rupees" : "Indian rupees"}. Leave blank for what they don&apos;t sell.</p>
        <div className="two">
          {ingredients.map(i => (
            <label key={i.id} style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8 }}>
              <span>{i.name} <span className="sub">per {i.unit}</span></span>
              <input type="number" min={0} step="0.01" value={form.prices[i.id] ?? ""} aria-label={`${i.name} price`}
                onChange={e => setForm({ ...form, prices: { ...form.prices, [i.id]: e.target.value } })} />
            </label>
          ))}
        </div>
        <p style={{ display: "flex", gap: 8 }}>
          <button className="pri" type="submit">{form.id ? "Save changes" : "Add supplier"}</button>
          {form.id && <button type="button" onClick={() => setForm(blank)}>Cancel</button>}
        </p>
      </form>
    </>
  );
}
