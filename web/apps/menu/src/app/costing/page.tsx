"use client";
import { useSearchParams } from "next/navigation";
import { Fragment, Suspense, useCallback, useEffect, useRef, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { useOutlets } from "@ng/ui/outlets";
import { PageHead } from "@ng/ui/page-head";

type Line = { ingredientId: number; ingredient: string; unit: string; quantity: number; unitCost: number | null; cost: number | null };
type Dish = { id: number; name: string; category: string; active: boolean; price: number | null; netPrice: number | null; cost: number;
  share: number | null; margin: number | null; unpriced: string[]; lines: Line[] };
type Ingredient = { id: number; name: string; unit: string; unitCost: number | null; supplier: string | null };
type Costing = { country: string; currency: string; taxNote: string; target: number; dishes: Dish[]; ingredients: Ingredient[]; averageShare: number | null };

const pct = (v: number | null) => (v === null ? "—" : `${(v * 100).toFixed(1)}%`);

export default function CostingPage() {
  return <Suspense><Costs /></Suspense>;
}

/** What each dish costs to make, from its recipe and the cheapest supplier price, against its price before tax. */
function Costs() {
  // The menu page links here with ?dish=…&country=… to open a new dish's recipe.
  const link = useSearchParams();
  const wanted = useRef(Number(link.get("dish")));
  const { outlets, error: noOutlets } = useOutlets();
  const [picked, setCountry] = useState(() => (["IN", "NP"].includes(link.get("country") ?? "") ? link.get("country") : null));
  // A restaurant with outlets only in Nepal starts on Nepal.
  const country = picked ?? (outlets || noOutlets ? (outlets?.length && outlets.every(o => o.countryCode === "NP") ? "NP" : "IN") : null);
  const [target, setTarget] = useState(30);
  const [d, setD] = useState<Costing | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const [edit, setEdit] = useState<{ ingredientId: number; quantity: string }[]>([]);
  const [ing, setIng] = useState({ name: "", unit: "kg" });

  const load = useCallback(() => {
    if (!country) return;
    call<Costing>(`/api/costing?country=${country}&target=${target / 100}`)
      .then(x => {
        setD(x); setError(null);
        const dish = x.dishes.find(y => y.id === wanted.current);
        wanted.current = 0;
        if (dish) { setOpen(dish.id); setEdit(dish.lines.length ? dish.lines.map(l => ({ ingredientId: l.ingredientId, quantity: String(l.quantity) })) : [{ ingredientId: 0, quantity: "" }]); }
      }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [country, target]);
  useEffect(load, [load]);

  const money = (v: number | null) => (v === null ? "—" : new Intl.NumberFormat("en-IN", { style: "currency", currency: d?.currency ?? "INR", maximumFractionDigits: 2 }).format(v));
  const toggle = (x: Dish) => {
    if (open === x.id) { setOpen(null); return; }
    setOpen(x.id);
    setEdit(x.lines.map(l => ({ ingredientId: l.ingredientId, quantity: String(l.quantity) })));
  };
  const save = (x: Dish) => call(`/api/menu/${x.id}/recipe`, { method: "PUT", body: JSON.stringify({
    lines: edit.filter(l => l.ingredientId && Number(l.quantity) > 0).map(l => ({ ingredientId: l.ingredientId, quantity: Number(l.quantity) })) }) })
    .then(() => { setOpen(null); load(); }).catch(e => setError(String(e.message ?? e)));
  const addIngredient = () => call("/api/ingredients", { method: "POST", body: JSON.stringify(ing) })
    .then(() => { setIng({ name: "", unit: "kg" }); load(); }).catch(e => setError(String(e.message ?? e)));
  // Bring the recipe the link asked for into view, once.
  const jumped = useRef(!link.get("dish"));
  const jump = useCallback((row: HTMLTableRowElement | null) => { 
    if (!row || jumped.current) return;
    jumped.current = true;
    // After the page change has scrolled to the top and the table has turned into cards on phones.
    setTimeout(() => row.scrollIntoView({ block: "center" }), 200);
  }, []);
  const over = d?.dishes.filter(x => x.share !== null && x.share > d.target && x.active).length ?? 0;

  return (
    <>
      <PageHead title="Recipe costs" sub="What each dish costs to make, against its price."
        help={<>Each dish&apos;s food cost from its recipe at the cheapest active supplier price in the country, against its price before tax.
        Click a dish to change its recipe; outlet stock goes down by these amounts with every sale.</>} />
      <div className="filters">
        <label>Country
          <select value={country ?? "IN"} onChange={e => setCountry(e.target.value)}><option value="IN">India</option><option value="NP">Nepal</option></select>
        </label>
        <label>Target food cost (%)
          <input type="number" min={5} max={80} value={target} onChange={e => setTarget(Number(e.target.value) || 30)} style={{ width: 90 }} />
        </label>
      </div>
      {error && <p className="err">{error}</p>}
      {d && <>
        <p>{d.taxNote} Average food cost {pct(d.averageShare)}; {over === 0 ? "every dish is within target." : `${over} dish${over === 1 ? " is" : "es are"} over ${target}%.`}</p>
        <table>
          <thead><tr><th>Dish</th><th className="num">Menu price</th><th className="num">Before tax</th><th className="num">Food cost</th>
            <th className="num">Food cost %</th><th className="num">Margin</th><th /></tr></thead>
          <tbody>
            {d.dishes.map(x => (
              <Fragment key={x.id}>
                <tr onClick={() => toggle(x)} style={{ cursor: "pointer", opacity: x.active ? 1 : 0.5 }}>
                  <td>{x.name} <span className="muted">· {x.category}</span></td>
                  <td className="num">{money(x.price)}</td><td className="num">{money(x.netPrice)}</td><td className="num">{x.unpriced.length ? "—" : money(x.cost)}</td>
                  <td className="num" style={{ color: x.share !== null && x.share > d.target ? "var(--bad)" : undefined, fontWeight: 600 }}>{pct(x.share)}</td>
                  <td className="num">{money(x.margin)}</td>
                  <td>{x.lines.length === 0 ? <span className="err">No recipe</span> : x.unpriced.length > 0 ? <span className="err">No price: {x.unpriced.join(", ")}</span> : ""}</td>
                </tr>
                {open === x.id && (
                  <tr ref={jump}><td colSpan={7}>
                    <table>
                      <thead><tr><th>Ingredient</th><th className="num">Amount</th><th className="num">Unit cost</th><th className="num">Cost</th><th /></tr></thead>
                      <tbody>
                        {edit.map((l, i) => {
                          const info = d.ingredients.find(g => g.id === l.ingredientId);
                          const cost = info?.unitCost != null && Number(l.quantity) > 0 ? info.unitCost * Number(l.quantity) : null;
                          return (
                            <tr key={i}>
                              <td><select value={l.ingredientId} onChange={e => setEdit(edit.map((y, j) => j === i ? { ...y, ingredientId: Number(e.target.value) } : y))}>
                                <option value={0}>Pick…</option>
                                {d.ingredients.map(g => <option key={g.id} value={g.id}>{g.name} ({g.unit})</option>)}
                              </select></td>
                              <td className="num"><input value={l.quantity} inputMode="decimal" style={{ width: 90 }} aria-label="Amount"
                                onChange={e => setEdit(edit.map((y, j) => j === i ? { ...y, quantity: e.target.value } : y))} /> {info?.unit}</td>
                              <td className="num">{info?.unitCost != null ? `${money(info.unitCost)} · ${info.supplier}` : "no supplier price"}</td>
                              <td className="num">{money(cost)}</td>
                              <td><button onClick={() => setEdit(edit.filter((_, j) => j !== i))}>Remove</button></td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                    <div className="filters">
                      <button onClick={() => setEdit([...edit, { ingredientId: 0, quantity: "" }])}>Add ingredient</button>
                      <button className="primary" onClick={() => save(x)}>Save recipe</button>
                      <button onClick={() => setOpen(null)}>Cancel</button>
                    </div>
                  </td></tr>
                )}
              </Fragment>
            ))}
          </tbody>
        </table>
        <h2>New ingredient</h2>
        <p className="muted">Every outlet starts tracking it at zero; add its price on the Suppliers page and a par level on the phone (Stock, Levels) to have it reordered.</p>
        <div className="filters">
          <label>Name <input value={ing.name} onChange={e => setIng({ ...ing, name: e.target.value })} placeholder="e.g. Chocolate syrup" /></label>
          <label>Unit <input value={ing.unit} onChange={e => setIng({ ...ing, unit: e.target.value })} style={{ width: 80 }} /></label>
          <button className="primary" disabled={ing.name.trim().length < 2 || !ing.unit.trim()} onClick={addIngredient}>Add</button>
        </div>
      </>}
    </>
  );
}
