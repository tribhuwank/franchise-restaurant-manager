"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Summary = { id: number; name: string; city: string; countryCode: "NP" | "IN"; currency: string; prefix: string; batches: number; expiringSoon: number; toSend: number };
type Stock = { ingredientId: number; name: string; unit: string; quantity: number; unitCost: number };
type Batch = { id: number; code: string; ingredientId: number; item: string; unit: string; quantity: number; remaining: number; unitCost: number;
  madeAt: string; useBy: string; daysLeft: number; status: string; note: string | null };
type ToSend = { outletId: number; outlet: string; lines: { purchaseOrderId: number; ingredientId: number; item: string; unit: string; quantity: number; orderedAt: string; available: number }[] };
type Line = { id: number; ingredientId: number; item: string; unit: string; quantity: number; receivedQuantity: number | null; batchCode: string | null; useBy: string | null; unitCost: number };
type Delivery = { id: number; outlet: string; status: string; currency: string; value: number; sentAt: string; receivedAt: string | null; lines: Line[] };
type Recipe = { id: number; ingredientId: number; item: string; unit: string; batchYield: number; shelfLifeDays: number; method: string | null;
  lines: { ingredientId: number; name: string; unit: string; quantity: number }[] };
type View = { kitchen: Summary; stock: Stock[]; batches: Batch[]; toSend: ToSend[]; deliveries: Delivery[]; recipes: Recipe[] };
type Ingredient = { id: number; name: string; unit: string };

const money = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
const qty = (v: number) => v.toLocaleString("en-IN", { maximumFractionDigits: 3 });
const day = (s: string) => new Date(s).toLocaleDateString("en-IN", { day: "numeric", month: "short" });

/** Central kitchens: book raw goods in, make batches with use-by dates, and send them to outlets oldest first. */
export default function CentralKitchenPage() {
  const [kitchens, setKitchens] = useState<Summary[]>([]);
  const [id, setId] = useState<number | null>(null);
  const [v, setV] = useState<View | null>(null);
  const [ings, setIngs] = useState<Ingredient[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const [make, setMake] = useState({ ingredientId: "", batches: "1" });
  const [goods, setGoods] = useState({ ingredientId: "", quantity: "", unitCost: "", supplier: "" });
  const [newK, setNewK] = useState({ name: "", city: "", countryCode: "NP", prefix: "" });
  const [recipe, setRecipe] = useState<{ ingredientId: string; batchYield: string; shelfLifeDays: string; method: string; lines: { ingredientId: string; quantity: string }[] } | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const loadList = useCallback(() => call<Summary[]>("/api/kitchens").then(l => { setKitchens(l); setId(cur => cur ?? (l.find(k => k.toSend > 0 || k.batches > 0) ?? l[0])?.id ?? null); }).catch(fail), []);
  useEffect(() => { loadList(); call<Ingredient[]>("/api/ingredients").then(setIngs).catch(fail); }, [loadList]);
  useEffect(() => { if (id !== null) call<View>(`/api/kitchens/${id}`).then(setV).catch(fail); }, [id]);

  async function act(path: string, body: unknown, done: string, method = "POST") {
    setMsg(null);
    try {
      const r = await call<View>(path, { method, body: body === undefined ? undefined : JSON.stringify(body) });
      if (r && "kitchen" in r) setV(r); else if (id !== null) setV(await call<View>(`/api/kitchens/${id}`));
      setMsg(done);
      loadList();
      return true;
    } catch (e) { fail(e); return false; }
  }
  const sendOutlet = (t: ToSend) => act(`/api/kitchens/${id}/deliveries`,
    { outletId: t.outletId, lines: t.lines.map(l => ({ ingredientId: l.ingredientId, quantity: l.quantity, purchaseOrderId: l.purchaseOrderId })) }, `Sent to ${t.outlet}.`);
  async function addKitchen(e: FormEvent) {
    e.preventDefault(); setMsg(null);
    try { const k = await call<Summary>("/api/kitchens", { method: "POST", body: JSON.stringify(newK) }); setNewK({ name: "", city: "", countryCode: "NP", prefix: "" }); await loadList(); setId(k.id); }
    catch (err) { fail(err); }
  }
  async function saveRecipe(e: FormEvent) {
    e.preventDefault();
    if (!recipe) return;
    if (await act("/api/kitchens/recipes", { ingredientId: Number(recipe.ingredientId), batchYield: Number(recipe.batchYield), shelfLifeDays: Number(recipe.shelfLifeDays),
      method: recipe.method, lines: recipe.lines.filter(l => l.ingredientId && l.quantity).map(l => ({ ingredientId: Number(l.ingredientId), quantity: Number(l.quantity) })) }, "Recipe saved.", "PUT")) setRecipe(null);
  }

  const cur = v?.kitchen.currency ?? "NPR";
  const live = v?.batches.filter(b => b.status === "Good" && b.remaining > 0) ?? [];
  return (
    <>
      <PageHead title="Central kitchen" sub="Ingredients in, batches made, deliveries out to outlets."
        help={<>Raw ingredients are booked in at cost, made into batches with a code and a use-by date, and sent to outlets oldest batch first. Outlets order with &ldquo;Order from central kitchen&rdquo; and receive deliveries on the phone. Received goods are the outlet&apos;s food purchase, owed to head office at cost (2400), and head office&apos;s income (4520).</>} />
      <div className="filters">
        <label>Kitchen<select value={id ?? ""} onChange={e => setId(Number(e.target.value))}>
          {kitchens.map(k => <option key={k.id} value={k.id}>{k.name} ({k.countryCode === "NP" ? "Nepal" : "India"})</option>)}
        </select></label>
      </div>
      {msg && <p>{msg}</p>}
      {v && <div className="kpis">
        <div><b>{v.kitchen.toSend}</b><span>Outlet orders to send</span></div>
        <div><b>{live.length}</b><span>Batches in the kitchen</span></div>
        <div><b>{v.kitchen.expiringSoon}</b><span>Use within 2 days</span></div>
        <div><b>{v.deliveries.filter(d => d.status === "Sent").length}</b><span>On the way to outlets</span></div>
      </div>}

      {v && <>
        <h2>To send</h2>
        {v.toSend.length === 0 && <p className="sub">No open orders from outlets.</p>}
        {v.toSend.map(t => (
          <div key={t.outletId} className="card">
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12 }}>
              <b>{t.outlet}</b>
              <button onClick={() => sendOutlet(t)} disabled={t.lines.some(l => l.available < l.quantity)}>Send all</button>
            </div>
            {t.lines.map(l => <div key={l.purchaseOrderId} style={{ fontSize: 14 }}>{qty(l.quantity)} {l.unit} {l.item} · ordered {day(l.orderedAt)}
              {l.available < l.quantity ? <span className="err"> · only {qty(l.available)} ready</span> : <span className="sub"> · {qty(l.available)} ready</span>}</div>)}
          </div>
        ))}

        <h2>Batches</h2>
        <form className="filters" onSubmit={e => { e.preventDefault(); act(`/api/kitchens/${id}/batches`, { ingredientId: Number(make.ingredientId), batches: Number(make.batches) }, "Batch made."); }}>
          <label>Make<select value={make.ingredientId} onChange={e => setMake({ ...make, ingredientId: e.target.value })}>
            <option value="">Choose…</option>{v.recipes.map(r => <option key={r.ingredientId} value={r.ingredientId}>{r.item} ({qty(r.batchYield)} {r.unit} a batch)</option>)}
          </select></label>
          <label>Batches<input type="number" min={1} max={50} style={{ width: 80 }} value={make.batches} onChange={e => setMake({ ...make, batches: e.target.value })} /></label>
          <button className="pri" disabled={!make.ingredientId}>Make</button>
        </form>
        <div className="scroll"><table>
          <thead><tr><th>Batch</th><th>Item</th><th className="num">Made</th><th className="num">Left</th><th className="num">Cost / unit</th><th>Use by</th><th /></tr></thead>
          <tbody>{v.batches.map(b => (
            <tr key={b.id} style={{ opacity: b.status === "Good" && b.remaining > 0 ? 1 : 0.55 }}>
              <td style={{ fontFamily: "ui-monospace, monospace" }}>{b.code}</td><td>{b.item}</td>
              <td className="num">{qty(b.quantity)} {b.unit}</td><td className="num">{qty(b.remaining)}</td><td className="num">{money(b.unitCost, cur)}</td>
              <td>{b.status === "Discarded" ? <span className="pill">Thrown away</span> : <>{day(b.useBy)} <span className={b.daysLeft <= 2 ? "err" : "sub"}>
                {b.daysLeft < 0 ? "· past" : b.daysLeft === 0 ? "· today" : `· ${b.daysLeft} days`}</span></>}</td>
              <td>{b.status === "Good" && b.remaining > 0 && <button className="linkish" onClick={() => {
                const reason = window.prompt(`Why is ${b.code} being thrown away?`);
                if (reason) act(`/api/kitchens/${id}/batches/${b.id}/discard`, { reason }, `${b.code} thrown away.`);
              }}>Throw away</button>}</td>
            </tr>
          ))}</tbody>
        </table></div>

        <h2>Deliveries</h2>
        <div className="scroll"><table>
          <thead><tr><th>#</th><th>Outlet</th><th>Sent</th><th>What</th><th className="num">Value</th><th>Status</th><th /></tr></thead>
          <tbody>{v.deliveries.map(d => (
            <tr key={d.id}>
              <td>{d.id}</td><td>{d.outlet}</td><td>{day(d.sentAt)}</td>
              <td style={{ fontSize: 14 }}>{d.lines.map(l => `${qty(l.receivedQuantity ?? l.quantity)} ${l.unit} ${l.item}${l.batchCode ? ` (${l.batchCode})` : ""}`).join(", ")}</td>
              <td className="num">{money(d.value, d.currency)}</td>
              <td><span className="pill">{d.status === "Sent" ? "On the way" : d.status}</span></td>
              <td>{d.status === "Sent" && <button className="linkish" onClick={() => act(`/api/kitchens/${id}/deliveries/${d.id}/cancel`, undefined, `Delivery ${d.id} cancelled; stock put back.`)}>Cancel</button>}</td>
            </tr>
          ))}</tbody>
        </table></div>

        <h2>Raw ingredients</h2>
        <form className="filters" onSubmit={e => { e.preventDefault(); act(`/api/kitchens/${id}/goods-in`, { ingredientId: Number(goods.ingredientId), quantity: Number(goods.quantity), unitCost: Number(goods.unitCost), supplier: goods.supplier || null }, "Booked in.").then(ok => ok && setGoods({ ingredientId: "", quantity: "", unitCost: "", supplier: "" })); }}>
          <label>Goods in<select value={goods.ingredientId} onChange={e => setGoods({ ...goods, ingredientId: e.target.value })}>
            <option value="">Choose…</option>{ings.map(i => <option key={i.id} value={i.id}>{i.name} ({i.unit})</option>)}</select></label>
          <label>Quantity<input style={{ width: 90 }} value={goods.quantity} onChange={e => setGoods({ ...goods, quantity: e.target.value })} /></label>
          <label>Cost per unit ({cur === "NPR" ? "Rs" : "₹"})<input style={{ width: 110 }} value={goods.unitCost} onChange={e => setGoods({ ...goods, unitCost: e.target.value })} /></label>
          <label>Supplier<input style={{ width: 160 }} value={goods.supplier} onChange={e => setGoods({ ...goods, supplier: e.target.value })} /></label>
          <button className="pri" disabled={!goods.ingredientId || !goods.quantity}>Book in</button>
        </form>
        <div className="scroll"><table>
          <thead><tr><th>Ingredient</th><th className="num">In the kitchen</th><th className="num">Average cost</th></tr></thead>
          <tbody>{v.stock.map(s => <tr key={s.ingredientId}><td>{s.name}</td><td className="num">{qty(s.quantity)} {s.unit}</td><td className="num">{money(s.unitCost, cur)} / {s.unit}</td></tr>)}</tbody>
        </table></div>

        <h2>Kitchen recipes</h2>
        <p className="sub">What one batch uses, makes and how many days it keeps. Shared by every kitchen.</p>
        <div className="scroll"><table>
          <thead><tr><th>Item</th><th className="num">A batch makes</th><th className="num">Keeps</th><th>Uses</th><th /></tr></thead>
          <tbody>{v.recipes.map(r => (
            <tr key={r.id}><td>{r.item}</td><td className="num">{qty(r.batchYield)} {r.unit}</td><td className="num">{r.shelfLifeDays} days</td>
              <td style={{ fontSize: 14 }}>{r.lines.map(l => `${qty(l.quantity)} ${l.unit} ${l.name}`).join(", ")}</td>
              <td><button className="linkish" onClick={() => setRecipe({ ingredientId: String(r.ingredientId), batchYield: String(r.batchYield), shelfLifeDays: String(r.shelfLifeDays), method: r.method ?? "",
                lines: [...r.lines.map(l => ({ ingredientId: String(l.ingredientId), quantity: String(l.quantity) })), { ingredientId: "", quantity: "" }] })}>Edit</button></td></tr>
          ))}</tbody>
        </table></div>
        {!recipe && <p><button onClick={() => setRecipe({ ingredientId: "", batchYield: "", shelfLifeDays: "3", method: "", lines: [{ ingredientId: "", quantity: "" }, { ingredientId: "", quantity: "" }] })}>Add a recipe</button></p>}
        {recipe && <form className="card" onSubmit={saveRecipe} style={{ display: "grid", gap: 10, maxWidth: 640 }}>
          <div className="filters">
            <label>Item made<select value={recipe.ingredientId} onChange={e => setRecipe({ ...recipe, ingredientId: e.target.value })}>
              <option value="">Choose…</option>{ings.map(i => <option key={i.id} value={i.id}>{i.name} ({i.unit})</option>)}</select></label>
            <label>A batch makes<input style={{ width: 90 }} value={recipe.batchYield} onChange={e => setRecipe({ ...recipe, batchYield: e.target.value })} /></label>
            <label>Keeps (days)<input style={{ width: 80 }} value={recipe.shelfLifeDays} onChange={e => setRecipe({ ...recipe, shelfLifeDays: e.target.value })} /></label>
          </div>
          {recipe.lines.map((l, i) => <div key={i} className="filters">
            <label>Uses<select value={l.ingredientId} onChange={e => { const lines = [...recipe.lines]; lines[i] = { ...l, ingredientId: e.target.value }; if (i === lines.length - 1) lines.push({ ingredientId: "", quantity: "" }); setRecipe({ ...recipe, lines }); }}>
              <option value="">—</option>{ings.map(x => <option key={x.id} value={x.id}>{x.name} ({x.unit})</option>)}</select></label>
            <label>Quantity<input style={{ width: 90 }} value={l.quantity} onChange={e => { const lines = [...recipe.lines]; lines[i] = { ...l, quantity: e.target.value }; setRecipe({ ...recipe, lines }); }} /></label>
          </div>)}
          <label className="sub">Method<textarea rows={2} value={recipe.method} onChange={e => setRecipe({ ...recipe, method: e.target.value })} /></label>
          <div style={{ display: "flex", gap: 8 }}><button className="pri">Save recipe</button><button type="button" className="linkish" onClick={() => setRecipe(null)}>Cancel</button></div>
        </form>}
      </>}

      <h2>Add a kitchen</h2>
      <form className="filters" onSubmit={addKitchen}>
        <label>Name<input value={newK.name} onChange={e => setNewK({ ...newK, name: e.target.value })} placeholder="Kathmandu central kitchen" /></label>
        <label>City<input style={{ width: 130 }} value={newK.city} onChange={e => setNewK({ ...newK, city: e.target.value })} /></label>
        <label>Country<select value={newK.countryCode} onChange={e => setNewK({ ...newK, countryCode: e.target.value })}><option value="NP">Nepal</option><option value="IN">India</option></select></label>
        <label>Batch letters<input style={{ width: 80 }} value={newK.prefix} onChange={e => setNewK({ ...newK, prefix: e.target.value })} placeholder="KTM" /></label>
        <button className="pri" disabled={!newK.name || !newK.prefix}>Add</button>
      </form>
    </>
  );
}
