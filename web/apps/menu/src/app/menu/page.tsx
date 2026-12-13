"use client";
import { useCallback, useEffect, useState } from "react";
import { call, money, pct, SignedOut, type CentralMenuItem } from "@ng/ui/api";

// Margin after tax and food cost. Nepal prices include 13% VAT; food cost is in INR (1 INR = 1.6 NPR).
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

  return (
    <>
      <h1>Central menu</h1>
      <p className="sub">One price per country. India prices are before 5% GST. Nepal prices include 13% VAT, as Nepal requires. Changes reach every outlet in that country.</p>
      {msg && <p>{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Item</th><th>Category</th><th>India ₹</th><th>Nepal Rs</th><th className="num">Food cost</th><th className="num">Margin India</th><th className="num">Margin Nepal</th></tr></thead>
          <tbody>
            {items.map(m => (
              <tr key={m.id}>
                <td>{m.name}</td><td>{m.category}</td>
                {(["IN", "NP"] as const).map(cc => (
                  <td key={cc}><input type="number" min={1} defaultValue={m.prices[cc]} aria-label={`${m.name} price ${cc}`} onBlur={e => save(m.id, cc, e.target.value)} /></td>
                ))}
                <td className="num">{money(m.foodCostInr)}</td>
                {(["IN", "NP"] as const).map(cc => { const x = margin(m, cc); return <td key={cc} className="num">{x === null ? "" : <span className="pill">{pct(x)}</span>}</td>; })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
