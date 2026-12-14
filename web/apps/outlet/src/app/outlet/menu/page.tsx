"use client";
import { useMemo, useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { artFor, Empty, initials, Loading, money, money2, PageHead, Pill, Toggle, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean };
type Line = { ingredientId: number; ingredient: string; unit: string; quantity: number; unitCost: number | null; cost: number | null };
type Dish = { id: number; name: string; category: string; active: boolean; price: number | null; netPrice: number | null; cost: number; share: number | null;
  margin: number | null; unpriced: string[]; lines: Line[] };
type Costing = { currency: string; taxNote: string; target: number; dishes: Dish[]; averageShare: number | null };

/** The outlet's menu with what goes into each dish: switch a dish off when it runs out, and see its recipe and cost. Head office owns the recipes. */
export default function MenuPage() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const menu = useLoad<MenuItem[]>(id ? `/api/outlets/${id}/menu` : null);
  const costing = useLoad<Costing>(id ? `/api/outlets/${id}/recipes` : null);
  const toast = useToast();
  const [cat, setCat] = useState("All");
  const [q, setQ] = useState("");
  const [pick, setPick] = useState<number | null>(null);
  const cats = useMemo(() => ["All", ...Array.from(new Set((menu.data ?? []).map(m => m.category)))], [menu.data]);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (!menu.data) return menu.error ? <p className="err">{menu.error}</p> : <Loading what="Loading the menu" />;

  const list = menu.data.filter(m => (cat === "All" || m.category === cat) && m.name.toLowerCase().includes(q.trim().toLowerCase()));
  const selected = menu.data.find(m => m.id === (pick ?? list[0]?.id));
  const dish = costing.data?.dishes.find(d => d.id === selected?.id);
  const off = menu.data.filter(m => !m.available).length;
  const toggle = (m: MenuItem, on: boolean) => call(`/api/outlets/${id}/menu/${m.id}/availability`, { method: "PUT", body: JSON.stringify({ available: on }) })
    .then(() => { toast.show(on ? `${m.name} is back on` : `${m.name} switched off for now`); menu.reload(); }).catch(toast.fail);

  return (
    <>
      <PageHead title="Menu & recipes" sub={`${menu.data.length} dishes${off ? `, ${off} switched off` : ""}. Switch a dish off when something runs out; head office sets prices and recipes.`} />
      <div className="o-grid split" style={{ gridTemplateColumns: "minmax(0, 1fr) minmax(0, 1.2fr)" }}>
        <section className="o-card">
          <div className="o-till-bar" style={{ marginBottom: 10 }}>
            <label className="o-search"><Icon name="Search" size={16} /><input value={q} onChange={e => setQ(e.target.value)} placeholder="Search dishes" aria-label="Search dishes" /></label>
          </div>
          <div className="o-choice" style={{ marginBottom: 12 }}>
            {cats.map(c => <button key={c} type="button" className="o-btn small" aria-pressed={cat === c} onClick={() => setCat(c)}>{c}</button>)}
          </div>
          {list.length === 0 ? <Empty icon="Search" title="No dishes match" /> : (
            <div className="o-list">
              {list.map(m => (
                <button key={m.id} type="button" className="o-item" onClick={() => setPick(m.id)}
                  style={{ font: "inherit", textAlign: "left", cursor: "pointer", borderColor: selected?.id === m.id ? "var(--red)" : undefined, opacity: m.available ? 1 : .6 }}>
                  <span className={`o-avatar ${artFor(m.category)}`} style={{ color: "#fff" }}>{initials(m.name)}</span>
                  <div><b>{m.name}</b><small>{m.category}</small></div>
                  <b>{money(m.price, m.currency)}</b>
                  {!m.available && <Pill tone="mute">Off</Pill>}
                </button>
              ))}
            </div>
          )}
        </section>

        {selected && (
          <section className="o-card" style={{ display: "grid", gap: 14, alignContent: "start" }}>
            <div className="o-crumb"><span>Menu</span><Icon name="ChevronRight" size={14} /><span>{selected.category}</span><Icon name="ChevronRight" size={14} /><b>{selected.name}</b></div>
            <div className="o-recipe-sec">
              <h3>Dish details</h3>
              <div style={{ display: "flex", gap: 14, alignItems: "center" }}>
                <span className={`o-avatar ${artFor(selected.category)}`} style={{ width: 76, height: 76, fontSize: 24, color: "#fff", borderRadius: 16 }}>{initials(selected.name)}</span>
                <div className="o-kv" style={{ flex: 1 }}>
                  <div><span>Menu category</span><b>{selected.category}</b></div>
                  <div><span>Price</span><b>{money2(selected.price, selected.currency)}</b></div>
                  <div><span>Dish code</span><b>#{selected.id}</b></div>
                </div>
              </div>
              <Toggle on={selected.available} label="On the menu today" help="Off hides it from the till, the website and table QR menus until you switch it back on." onChange={on => toggle(selected, on)} />
            </div>
            <div className="o-recipe-sec">
              <h3>Ingredients</h3>
              {!costing.data ? <Loading /> : !dish || dish.lines.length === 0 ? <Empty icon="BookOpen" title="No recipe yet">Head office adds the recipe; stock comes off automatically once it&apos;s there.</Empty> : (
                <div className="o-scroll"><table className="o-table">
                  <thead><tr><th>Item</th><th className="num">Net qty</th><th>Unit</th><th className="num">Cost</th></tr></thead>
                  <tbody>{dish.lines.map(l => (
                    <tr key={l.ingredientId}><td>{l.ingredient}</td><td className="num">{l.quantity}</td><td>{l.unit}</td>
                      <td className="num">{l.cost == null ? <Pill tone="mute">no price</Pill> : money2(l.cost, costing.data!.currency)}</td></tr>
                  ))}</tbody>
                </table></div>
              )}
            </div>
            {dish && costing.data && (
              <div className="o-recipe-sec">
                <h3>Portion and cost</h3>
                <div className="o-kv">
                  <div><span>Food cost a portion</span><b>{money2(dish.cost, costing.data.currency)}</b></div>
                  <div><span>Price before tax</span><b>{money2(dish.netPrice, costing.data.currency)}</b></div>
                  <div><span>Food cost share</span><b style={{ color: dish.share != null && dish.share > costing.data.target ? "var(--bad)" : undefined }}>{dish.share == null ? "–" : `${Math.round(dish.share * 100)}%`}</b></div>
                  <div><span>Kept a portion</span><b>{money2(dish.margin, costing.data.currency)}</b></div>
                </div>
                <p className="sub" style={{ fontSize: 12.5, margin: 0 }}>
                  {dish.unpriced.length ? `No supplier price yet for ${dish.unpriced.join(", ")}, so the share isn't worked out. ` : ""}
                  Target food cost is {Math.round(costing.data.target * 100)}% of the price before tax. {costing.data.taxNote}
                </p>
              </div>
            )}
          </section>
        )}
      </div>
      {toast.node}
    </>
  );
}
