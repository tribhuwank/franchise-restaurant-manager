"use client";
import { useCallback, useEffect, useState, type ChangeEvent, type FormEvent } from "react";
import { call, money, pct, SignedOut, upload, type CentralMenuItem } from "@ng/ui/api";
import Link from "@ng/ui/link";
import { DishArt, Sheet, Tabs } from "@ng/ui/outlet-kit";
import { useOutlets } from "@ng/ui/outlets";
import { PageHead } from "@ng/ui/page-head";
import { useHas } from "@ng/ui/parts";
import { shrinkPhoto } from "@ng/ui/photo";

const ALLERGENS = ["Gluten", "Dairy", "Egg", "Nuts", "Peanuts", "Soy", "Sesame", "Fish", "Shellfish", "Mustard"];
/** Packaged products have a label and stock of their own, so their page looks after them. */
const PACKAGED = "Ready to Cook";
type Country = "IN" | "NP";
const COUNTRIES: Record<Country, { name: string; sign: string; tax: string }> = {
  IN: { name: "India", sign: "₹", tax: "before 5% GST" },
  NP: { name: "Nepal", sign: "Rs", tax: "with 13% VAT" },
};

// Margin after tax and food cost. Nepal prices include 13% VAT; food cost is in INR (1 INR = 1.6 NPR). No food cost yet means no margin to show.
const margin = (m: CentralMenuItem, cc: Country) => {
  const p = m.prices[cc];
  if (!p || !m.foodCostInr) return null;
  return cc === "IN" ? 1 - m.foodCostInr / p : 1 - (m.foodCostInr * 1.6) / (p / 1.13);
};
const recipeLink = (id: number, cc: Country) => `/costing?dish=${id}&country=${cc}`;
const errText = (e: unknown) => (e instanceof Error ? e.message : String(e));

export default function MenuPage() {
  const { outlets } = useOutlets();
  const recipes = useHas()("Stock");
  const [items, setItems] = useState<CentralMenuItem[] | null>(null);
  const [msg, setMsg] = useState<{ text: string; bad?: boolean } | null>(null);
  const [tab, setTab] = useState<"On the menu" | "Off the menu">("On the menu");
  const [adding, setAdding] = useState(false);
  const [editing, setEditing] = useState<CentralMenuItem | null>(null);
  const say = (text: string) => setMsg({ text });
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg({ text: errText(e), bad: true }); }, []);
  const load = useCallback(() => { call<CentralMenuItem[]>("/api/menu").then(setItems).catch(fail); }, [fail]);
  useEffect(load, [load]);

  // Only the countries the restaurant has outlets in. Before the first outlet, both.
  const here = (["IN", "NP"] as const).filter(cc => !outlets?.length || outlets.some(o => o.countryCode === cc));
  const list = items ?? [];
  const off = list.filter(m => !m.active);
  const shown = tab === "Off the menu" ? off : list.filter(m => m.active);
  const categories = [...new Set(list.map(m => m.category))].filter(c => c !== PACKAGED).sort();

  async function save(m: CentralMenuItem, cc: Country, value: string) {
    const price = Number(value);
    if (!(price > 0) || price === m.prices[cc]) return;
    try {
      await call(`/api/menu/${m.id}/prices/${cc}`, { method: "PUT", body: JSON.stringify({ price }) });
      say(`${m.name}: price saved for ${COUNTRIES[cc].name}.`);
      load();
    } catch (e) { fail(e); }
  }

  async function setActive(m: CentralMenuItem, active: boolean) {
    try {
      await call(`/api/menu/${m.id}/active`, { method: "PUT", body: JSON.stringify({ active }) });
      say(active ? `${m.name} is back on the menu.` : `${m.name} is off the menu at every outlet. Bring it back from "Off the menu".`);
      setEditing(null);
      if (active && off.length === 1) setTab("On the menu");
      load();
    } catch (e) { setEditing(null); fail(e); }
  }

  return (
    <>
      <PageHead title="Central menu" sub="Dishes, prices, diet and allergens for every outlet."
        help={<>One price per country. {here.includes("IN") && "India prices are before 5% GST. "}{here.includes("NP") && "Nepal prices include 13% VAT, as Nepal requires. "}Changes
          reach every outlet in that country. Tag each dish&apos;s allergens and diet so outlets can warn guests with allergies. A dish taken off the menu keeps its past sales and can come back.</>}>
        <button type="button" className="pri" onClick={() => setAdding(true)} disabled={!outlets || !items}>Add a dish</button>
      </PageHead>
      {msg && <p className={msg.bad ? "err" : "notice"} role={msg.bad ? "alert" : "status"}>{msg.text}</p>}
      {off.length > 0 && <Tabs label="Which dishes" tabs={["On the menu", "Off the menu"] as const} value={tab} onChange={setTab} counts={{ "Off the menu": off.length }} />}
      <div className="scroll">
        <table>
          <thead><tr><th>Item</th><th>Category</th>{here.map(cc => <th key={cc}>{COUNTRIES[cc].name} {COUNTRIES[cc].sign}</th>)}{recipes && <><th className="num">Food cost</th>
            {here.map(cc => <th key={cc} className="num">Margin {COUNTRIES[cc].name}</th>)}</>}<th>Diet</th><th>Allergens</th><th /></tr></thead>
          <tbody>
            {shown.map(m => (
              <tr key={m.id}>
                <td><span className="dish-name"><DishArt dish={m} className="o-avatar" />{m.name}</span></td><td>{m.category}</td>
                {here.map(cc => (
                  <td key={cc}><input type="number" min={1} step="any" defaultValue={m.prices[cc]} aria-label={`${m.name} price ${cc}`} onBlur={e => save(m, cc, e.target.value)} /></td>
                ))}
                {recipes && <><td className="num">{m.foodCostInr ? money(m.foodCostInr) : <Link href={recipeLink(m.id, here[0])}>From recipe</Link>}</td>
                {here.map(cc => { const x = margin(m, cc); return <td key={cc} className="num">{x === null ? "—" : <span className="pill">{pct(x)}</span>}</td>; })}</>}
                <td>{m.diet ?? "Non-veg"}</td>
                <td>{m.allergens?.length ? m.allergens.join(", ") : <span className="muted">None marked</span>}</td>
                <td>{m.active || m.category === PACKAGED ? <button type="button" className="small" onClick={() => setEditing(m)} aria-label={`Edit ${m.name}`}>Edit</button>
                  : <button type="button" className="small nowrap" onClick={() => setActive(m, true)} aria-label={`Bring back ${m.name}`}>Bring back</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {adding && <AddDish countries={here} categories={categories} onClose={() => setAdding(false)} onSaved={load} />}
      {editing && <EditDish dish={editing} categories={categories} onClose={() => setEditing(null)} onOff={() => setActive(editing, false)} onPhoto={load}
        onSaved={name => { setEditing(null); say(`${name} saved. Outlets see its allergens on the front-of-house menu guard.`); load(); }} />}
    </>
  );
}

/** Pick a category that's in use, or type a new one. */
function Category({ categories, value, onChange }: { categories: string[]; value: string; onChange: (v: string) => void }) {
  const [typing, setTyping] = useState(categories.length === 0);
  return (
    <>
      <label>Category
        {typing ? <input value={value} onChange={e => onChange(e.target.value)} maxLength={40} required placeholder="e.g. Momo" /> : (
          <select value={value} onChange={e => { if (e.target.value === "+") { setTyping(true); onChange(""); } else onChange(e.target.value); }} required>
            <option value="">Pick…</option>{categories.map(c => <option key={c}>{c}</option>)}<option value="+">New category…</option>
          </select>
        )}
      </label>
      {typing && categories.length > 0 && <button type="button" className="linkish" style={{ justifySelf: "start", marginTop: -6 }} onClick={() => { setTyping(false); onChange(""); }}>Pick one in use instead</button>}
    </>
  );
}

/** The dish's diet and allergens, which outlets use to warn guests. */
function Tags({ diet, setDiet, allergens, setAllergens }: { diet: string; setDiet: (v: string) => void; allergens: string[]; setAllergens: (v: string[]) => void }) {
  return (
    <>
      <div className="o-field"><span>Diet</span>
        <div className="o-choice">{["", "Vegetarian", "Vegan", "Non-vegetarian"].map(d => <button key={d} type="button" aria-pressed={diet === d} onClick={() => setDiet(d)}>{d || "Not set"}</button>)}</div></div>
      <div className="o-field"><span>Allergens in it</span>
        <div className="o-choice">{ALLERGENS.map(a => <button key={a} type="button" aria-pressed={allergens.includes(a)}
          onClick={() => setAllergens(allergens.includes(a) ? allergens.filter(x => x !== a) : [...allergens, a])}>{a}</button>)}</div>
        <span className="hint">Leave all off only if you have checked there are none.</span></div>
    </>
  );
}

function AddDish({ countries, categories, onClose, onSaved }: { countries: Country[]; categories: string[]; onClose: () => void; onSaved: () => void }) {
  const [name, setName] = useState("");
  const [category, setCategory] = useState("");
  const [prices, setPrices] = useState<Partial<Record<Country, string>>>({});
  const [diet, setDiet] = useState("");
  const [allergens, setAllergens] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [added, setAdded] = useState<{ id: number; name: string } | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError(null);
    try {
      const { id } = await call<{ id: number }>("/api/menu", { method: "POST", body: JSON.stringify({
        name, category, prices: Object.fromEntries(countries.map(cc => [cc, Number(prices[cc])])), allergens, diet: diet || null }) });
      setAdded({ id, name: name.trim() });
      onSaved();
    } catch (err) { setError(errText(err)); }
    finally { setBusy(false); }
  }
  const another = () => { setAdded(null); setName(""); setPrices({}); setDiet(""); setAllergens([]); };

  const recipes = useHas()("Stock");

  if (added) return (
    <Sheet title={`${added.name} is on the menu`} onClose={onClose}>
      <p>Outlets can sell it now. To give it a photo, press Edit next to it in the list. {recipes && "Add its recipe next, so stock goes down as it sells and you see what it costs to make."}</p>
      {recipes && <Link className="pri" href={recipeLink(added.id, countries[0])}>Add its recipe</Link>}
      <button type="button" onClick={another}>Add another dish</button>
    </Sheet>
  );
  return (
    <Sheet title="Add a dish" onClose={onClose}>
      <form className="o-form" onSubmit={submit}>
        <label>Name<input value={name} onChange={e => setName(e.target.value)} maxLength={80} required autoFocus placeholder="e.g. Veg momo" /></label>
        <Category categories={categories} value={category} onChange={setCategory} />
        <div className="row">
          {countries.map(cc => (
            <label key={cc}>{countries.length > 1 ? `${COUNTRIES[cc].name} price` : "Price"} ({COUNTRIES[cc].sign})
              <input type="number" inputMode="decimal" min={0.01} max={1000000} step="any" required value={prices[cc] ?? ""} onChange={e => setPrices({ ...prices, [cc]: e.target.value })} />
              <span className="hint">The price on the menu, {COUNTRIES[cc].tax}.</span></label>
          ))}
        </div>
        <Tags diet={diet} setDiet={setDiet} allergens={allergens} setAllergens={setAllergens} />
        {error && <p className="err" role="alert">{error}</p>}
        <button type="submit" className="pri" disabled={busy}>{busy ? "Saving…" : "Add to the menu"}</button>
      </form>
    </Sheet>
  );
}

/** The dish's photo on the order screens. It saves as soon as one is picked. */
function Photo({ dish, onChanged }: { dish: CentralMenuItem; onChanged: () => void }) {
  const [photo, setPhoto] = useState({ photoUrl: dish.photoUrl, photoIsSample: dish.photoIsSample });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  async function change(work: () => Promise<typeof photo>) {
    setBusy(true); setError(null);
    try { setPhoto(await work()); onChanged(); }
    catch (e) { setError(errText(e)); }
    finally { setBusy(false); }
  }
  const pick = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (file) change(async () => upload(`/api/menu/${dish.id}/photo`, await shrinkPhoto(file)));
  };
  return (
    <div className="o-field"><span>Photo</span>
      <div className="dish-photo">
        <DishArt dish={{ ...dish, photoUrl: photo.photoUrl }} className="o-avatar" />
        <div>
          <label className={`filebtn${busy ? " busy" : ""}`}>{busy ? "Saving…" : photo.photoUrl && !photo.photoIsSample ? "Change photo" : "Add your photo"}
            <input type="file" accept="image/*" className="sr-only" onChange={pick} disabled={busy} /></label>
          {photo.photoUrl && <button type="button" onClick={() => change(() => call(`/api/menu/${dish.id}/photo`, { method: "DELETE" }))} disabled={busy}>Remove</button>}
        </div>
      </div>
      <span className="hint">{photo.photoIsSample ? "This is a stock photo. Customers see a note that it is for illustration. Add one of your own dish." : "Staff and customers see it when they order."}</span>
      {error && <p className="err" role="alert">{error}</p>}
    </div>
  );
}

function EditDish({ dish, categories, onClose, onSaved, onOff, onPhoto }: { dish: CentralMenuItem; categories: string[]; onClose: () => void; onSaved: (name: string) => void; onOff: () => void; onPhoto: () => void }) {
  const [name, setName] = useState(dish.name);
  const [category, setCategory] = useState(dish.category);
  const [diet, setDiet] = useState(dish.diet ?? "");
  const [allergens, setAllergens] = useState(dish.allergens ?? []);
  const [error, setError] = useState<string | null>(null);
  const packaged = dish.category === PACKAGED;
  async function submit(e: FormEvent) {
    e.preventDefault();
    try {
      if (!packaged) await call(`/api/menu/${dish.id}`, { method: "PUT", body: JSON.stringify({ name, category }) });
      await call(`/api/menu/${dish.id}/tags`, { method: "PUT", body: JSON.stringify({ allergens, diet: diet || null }) });
      onSaved(name.trim());
    }
    catch (err) { setError(errText(err)); }
  }
  return (
    <Sheet title={`Edit ${dish.name}`} onClose={onClose}>
      <form className="o-form" onSubmit={submit}>
        <Photo dish={dish} onChanged={onPhoto} />
        {packaged ? <p style={{ margin: 0 }}>This is a packaged product. Change its name, or take it off sale, on the <Link href="/ready-to-cook">Ready to Cook page</Link>.</p> : <>
          <label>Name<input value={name} onChange={e => setName(e.target.value)} maxLength={80} required />
            <span className="hint">Past bills keep the name it was sold under.</span></label>
          <Category categories={categories} value={category} onChange={setCategory} />
        </>}
        <Tags diet={diet} setDiet={setDiet} allergens={allergens} setAllergens={setAllergens} />
        {error && <p className="err" role="alert">{error}</p>}
        <button type="submit" className="pri">Save</button>
      </form>
      {!packaged && <><hr style={{ width: "100%", border: 0, borderTop: "1px solid var(--line)", margin: 0 }} />
      <p className="sub" style={{ margin: 0 }}>Not selling it any more? Take it off at every outlet. Its sales, recipe and prices are kept, and you can bring it back.</p>
      <button type="button" onClick={onOff}>Take off the menu</button></>}
    </Sheet>
  );
}
