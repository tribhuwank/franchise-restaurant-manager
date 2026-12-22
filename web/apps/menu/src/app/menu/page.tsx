"use client";
import { useCallback, useEffect, useState } from "react";
import { call, money, pct, SignedOut, type CentralMenuItem } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

// Margin after tax and food cost. Nepal prices include 13% VAT; food cost is in INR (1 INR = 1.6 NPR).
const ALLERGENS = ["Gluten", "Dairy", "Egg", "Nuts", "Peanuts", "Soy", "Sesame", "Fish", "Shellfish", "Mustard"];

const margin = (m: CentralMenuItem, cc: "IN" | "NP") => {
  const p = m.prices[cc];
  if (!p) return null;
  return cc === "IN" ? 1 - m.foodCostInr / p : 1 - (m.foodCostInr * 1.6) / (p / 1.13);
};

export default function MenuPage() {
  const [items, setItems] = useState<CentralMenuItem[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const load = useCallback(() => { call<CentralMenuItem[]>("/api/menu").then(setItems).catch(e => { if (!(e instanceof SignedOut)) setMsg(String(e.message ?? e)); }); }, []);
  useEffect(load, [load]);

  async function save(id: number, cc: "IN" | "NP", value: string) {
    const price = Number(value);
    if (!(price > 0)) return;
    await call(`/api/menu/${id}/prices/${cc}`, { method: "PUT", body: JSON.stringify({ price }) });
    setMsg(`Price saved for ${cc === "IN" ? "India" : "Nepal"}.`);
    load();
  }

  async function tags(m: CentralMenuItem, allergens: string[], diet: string | null) {
    try {
      await call(`/api/menu/${m.id}/tags`, { method: "PUT", body: JSON.stringify({ allergens, diet }) });
      setMsg(`Allergens saved for ${m.name}. Outlets see them on the front-of-house menu guard.`);
      load();
    } catch (e) { setMsg(String((e as Error).message ?? e)); }
  }

  return (
    <>
      <PageHead title="Central menu" sub="Prices, diet and allergens for every outlet."
        help={<>One price per country. India prices are before 5% GST. Nepal prices include 13% VAT, as Nepal requires. Changes reach every outlet in that country. Tag each dish&apos;s allergens and diet so outlets can warn guests with allergies.</>} />
      {msg && <p>{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Item</th><th>Category</th><th>India ₹</th><th>Nepal Rs</th><th className="num">Food cost</th><th className="num">Margin India</th><th className="num">Margin Nepal</th><th>Diet</th><th>Allergens</th></tr></thead>
          <tbody>
            {items.map(m => (
              <tr key={m.id}>
                <td>{m.name}</td><td>{m.category}</td>
                {(["IN", "NP"] as const).map(cc => (
                  <td key={cc}><input type="number" min={1} defaultValue={m.prices[cc]} aria-label={`${m.name} price ${cc}`} onBlur={e => save(m.id, cc, e.target.value)} /></td>
                ))}
                <td className="num">{money(m.foodCostInr)}</td>
                {(["IN", "NP"] as const).map(cc => { const x = margin(m, cc); return <td key={cc} className="num">{x === null ? "" : <span className="pill">{pct(x)}</span>}</td>; })}
                <td><select value={m.diet ?? ""} aria-label={`${m.name} diet`} onChange={e => tags(m, m.allergens ?? [], e.target.value || null)}>
                  <option value="">Non-veg</option><option>Vegetarian</option><option>Vegan</option></select></td>
                <td><div className="allergen-picks">{ALLERGENS.map(a => {
                  const on = (m.allergens ?? []).includes(a);
                  return <button key={a} type="button" aria-pressed={on} className={on ? "pill" : "ghost"} style={{ fontSize: 12, padding: "2px 8px", margin: 2 }}
                    onClick={() => tags(m, on ? (m.allergens ?? []).filter(x => x !== a) : [...(m.allergens ?? []), a], m.diet ?? null)}>{a}</button>;
                })}</div></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
