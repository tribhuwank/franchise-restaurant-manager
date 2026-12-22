"use client";
import QRCode from "qrcode";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { ean13Bits } from "@ng/ui/ean13";
import { PageHead } from "@ng/ui/page-head";

type Batch = { id: number; code: string; kitchen: string; remaining: number; madeOn: string; useBy: string; daysLeft: number };
type Product = { id: number; sku: string; barcode: string; ingredientId: number; menuItemId: number; name: string; netQuantity: string; description: string | null;
  ingredientsText: string; allergens: string | null; veg: boolean; storage: string | null; cookingSteps: string | null; cookMinutes: number | null; serves: number | null;
  priceNP: number | null; priceIN: number | null; active: boolean; hasKitchenRecipe: boolean; shelfLifeDays: number | null; outletStock: number; kitchenStock: number;
  soldLast30Days: number; batches: Batch[] };
const blank = { id: 0, name: "", netQuantity: "", description: "", ingredientsText: "", allergens: "", veg: true, storage: "Store in a cool, dry place.", cookingSteps: "",
  cookMinutes: "", serves: "", priceNP: "", priceIN: "", active: true };
type Form = typeof blank;
const date = (s: string) => new Date(s + "T00:00").toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });

function Barcode({ code }: { code: string }) {
  const bits = ean13Bits(code);
  if (!bits) return null;
  return (
    <svg viewBox="0 0 113 64" width={170} role="img" aria-label={`Barcode ${code}`}>
      <rect width="113" height="64" fill="#fff" />
      {bits.split("").map((b, i) => b === "1" ? <rect key={i} x={9 + i} y={2} width={1} height={[0, 1, 2, 45, 46, 47, 48, 49, 92, 93, 94].includes(i) ? 54 : 49} fill="#000" /> : null)}
      <text x="3" y="62" fontSize="8" fontFamily="monospace">{code[0]}</text>
      <text x="14" y="62" fontSize="8" fontFamily="monospace" letterSpacing="1.6">{code.slice(1, 7)}</text>
      <text x="60" y="62" fontSize="8" fontFamily="monospace" letterSpacing="1.6">{code.slice(7)}</text>
    </svg>
  );
}

/** Label for one pack: what the law asks for on packaged food, plus barcode, batch, use-by and a QR to the cooking page. */
function PackLabel({ p, batch, country, licence }: { p: Product; batch: Batch | null; country: "NP" | "IN"; licence: string | null }) {
  const [qr, setQr] = useState("");
  useEffect(() => { QRCode.toString(`${window.location.origin}/rtc/${p.sku}`, { type: "svg", margin: 0, errorCorrectionLevel: "M" }).then(setQr); }, [p.sku]);
  const price = country === "NP" ? p.priceNP : p.priceIN;
  return (
    <div className="pack-label">
      <div className="pl-head">
        {/* eslint-disable-next-line @next/next/no-img-element */}
        <img src="/emblem.png" alt="" width={34} height={34} />
        <div><b>Nepali Grains</b><small>READY TO COOK</small></div>
        {country === "IN" && <span className={`vegmark ${p.veg ? "veg" : "nonveg"}`} aria-label={p.veg ? "Vegetarian" : "Non-vegetarian"}><i /></span>}
      </div>
      <h3>{p.name}</h3>
      <div className="pl-row"><span>Net quantity</span><b>{p.netQuantity}</b></div>
      <p><b>Ingredients:</b> {p.ingredientsText}</p>
      {p.allergens && <p><b>Allergens:</b> {p.allergens}</p>}
      {p.storage && <p>{p.storage}</p>}
      <div className="pl-row"><span>Batch</span><b>{batch?.code ?? "________"}</b></div>
      <div className="pl-row"><span>Packed on</span><b>{batch ? date(batch.madeOn) : "________"}</b></div>
      <div className="pl-row"><span>Use by</span><b>{batch ? date(batch.useBy) : "________"}</b></div>
      {price !== null && <div className="pl-row"><span>{country === "IN" ? "MRP (incl. of all taxes)" : "Price (incl. VAT)"}</span><b>{country === "IN" ? "₹" : "Rs"} {price}</b></div>}
      <div className="pl-foot">
        <Barcode code={p.barcode} />
        {qr && <div className="pl-qr" dangerouslySetInnerHTML={{ __html: qr }} />}
      </div>
      <small>Scan for cooking steps · {country === "IN" ? "FSSAI Lic. No." : "DFTQC reg."} {licence || "______________"}</small>
    </div>
  );
}

/** Ready to Cook: packaged products, their stock and batches, and printable pack labels. */
export default function ReadyToCookPage() {
  const [list, setList] = useState<Product[]>([]);
  const [form, setForm] = useState<Form | null>(null);
  const [label, setLabel] = useState<{ id: number; batchId: number | null; country: "NP" | "IN" } | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => call<Product[]>("/api/ready-to-cook").then(l => { setList(l); setLabel(cur => cur ?? (l[0] ? { id: l[0].id, batchId: l[0].batches[0]?.id ?? null, country: l[0].priceNP ? "NP" : "IN" } : null)); }).catch(fail), []);
  useEffect(() => { load(); }, [load]);
  // Licence numbers printed on the labels come from Settings (Business and tax).
  const [licences, setLicences] = useState<Record<string, string | null>>({});
  useEffect(() => {
    call<{ settings: { key: string; values: { scope: string; value: string | null }[] }[] }>("/api/settings")
      .then(r => setLicences(Object.fromEntries((r.settings.find(s => s.key === "business.packagedFoodLicence")?.values ?? []).map(v => [v.scope, v.value]))))
      .catch(() => setLicences({}));
  }, []);

  async function save() {
    if (!form) return;
    setMsg(null);
    const body = { name: form.name, netQuantity: form.netQuantity, description: form.description || null, ingredientsText: form.ingredientsText, allergens: form.allergens || null,
      veg: form.veg, storage: form.storage || null, cookingSteps: form.cookingSteps || null, cookMinutes: form.cookMinutes ? Number(form.cookMinutes) : null,
      serves: form.serves ? Number(form.serves) : null, priceNP: form.priceNP ? Number(form.priceNP) : null, priceIN: form.priceIN ? Number(form.priceIN) : null, active: form.active };
    try {
      await call(form.id ? `/api/ready-to-cook/${form.id}` : "/api/ready-to-cook", { method: form.id ? "PUT" : "POST", body: JSON.stringify(body) });
      setForm(null); setMsg("Saved."); load();
    } catch (e) { fail(e); }
  }
  const edit = (p: Product) => setForm({ id: p.id, name: p.name, netQuantity: p.netQuantity, description: p.description ?? "", ingredientsText: p.ingredientsText,
    allergens: p.allergens ?? "", veg: p.veg, storage: p.storage ?? "", cookingSteps: p.cookingSteps ?? "", cookMinutes: p.cookMinutes ? String(p.cookMinutes) : "",
    serves: p.serves ? String(p.serves) : "", priceNP: p.priceNP ? String(p.priceNP) : "", priceIN: p.priceIN ? String(p.priceIN) : "", active: p.active });
  const set = (k: keyof Form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => form && setForm({ ...form, [k]: e.target.value });
  const lp = label ? list.find(p => p.id === label.id) : null;

  return (
    <>
      <PageHead title="Ready to Cook" sub="Packaged products, their stock and their labels."
        help={<>Packaged Nepali Grains products sold at the till and on the website (menu category &ldquo;Ready to Cook&rdquo;). Each product is also a stock item counted in packs: the central kitchen makes it in batches (set its recipe on <a href="/central-kitchen">Central kitchen</a>), outlets order and receive packs, and every sale takes one off the shelf. Print labels with batch, use-by, barcode and a QR code to the cooking steps. Check label rules and the tax rate for packaged food with your food-safety adviser and accountant.</>} />
      <div className="kpis">
        <div><b>{list.filter(p => p.active).length}</b><span>Products on sale</span></div>
        <div><b>{list.reduce((a, p) => a + p.outletStock, 0)}</b><span>Packs in outlets</span></div>
        <div><b>{list.reduce((a, p) => a + p.kitchenStock, 0)}</b><span>Packs in kitchens</span></div>
        <div><b>{list.reduce((a, p) => a + p.soldLast30Days, 0)}</b><span>Sold in 30 days</span></div>
      </div>
      {msg && <p role="status">{msg}</p>}
      <div className="scroll"><table>
        <thead><tr><th>Product</th><th>Price</th><th className="num">In outlets</th><th className="num">In kitchens</th><th>Batches</th><th className="num">Sold 30 days</th><th /></tr></thead>
        <tbody>{list.map(p => <tr key={p.id} style={{ opacity: p.active ? 1 : 0.5 }}>
          <td><b>{p.name}</b> <span className="sub">{p.netQuantity}</span><div className="sub" style={{ margin: 0, fontSize: 13 }}>{p.sku} · {p.barcode}{p.hasKitchenRecipe ? ` · keeps ${p.shelfLifeDays} days` : ""}</div>
            {!p.hasKitchenRecipe && <div className="err" style={{ fontSize: 13 }}>No kitchen recipe yet</div>}</td>
          <td>{p.priceNP ? `Rs ${p.priceNP}` : ""}{p.priceNP && p.priceIN ? " · " : ""}{p.priceIN ? `₹ ${p.priceIN}` : ""}</td>
          <td className="num">{p.outletStock}</td><td className="num">{p.kitchenStock}</td>
          <td>{p.batches.length === 0 ? <span className="sub">–</span> : p.batches.map(b => <div key={b.id} style={{ fontSize: 13 }}>{b.code} · {b.remaining} left · <span className={b.daysLeft <= 7 ? "err" : ""}>use by {date(b.useBy)}</span></div>)}</td>
          <td className="num">{p.soldLast30Days}</td>
          <td style={{ whiteSpace: "nowrap" }}><button className="linkish" onClick={() => setLabel({ id: p.id, batchId: p.batches[0]?.id ?? null, country: p.priceNP ? "NP" : "IN" })}>Label</button>{" "}
            <button className="linkish" onClick={() => edit(p)}>Edit</button></td>
        </tr>)}</tbody>
      </table></div>
      {!form && <p><button onClick={() => setForm(blank)}>New product</button></p>}

      {form && <div className="card" style={{ maxWidth: 860, display: "grid", gap: 8 }}>
        <h3 style={{ margin: 0 }}>{form.id ? `Edit ${form.name}` : "New product"}</h3>
        <div className="filters">
          <label style={{ flex: "1 1 240px" }}>Name<input value={form.name} onChange={set("name")} /></label>
          <label>Net quantity<input value={form.netQuantity} onChange={set("netQuantity")} placeholder="500 g" style={{ width: 100 }} /></label>
          <label>Price Nepal (Rs, incl. VAT)<input inputMode="decimal" value={form.priceNP} onChange={set("priceNP")} style={{ width: 120 }} /></label>
          <label>MRP India (₹)<input inputMode="decimal" value={form.priceIN} onChange={set("priceIN")} style={{ width: 120 }} /></label>
          <label>Cook time (min)<input inputMode="numeric" value={form.cookMinutes} onChange={set("cookMinutes")} style={{ width: 90 }} /></label>
          <label>Serves<input inputMode="numeric" value={form.serves} onChange={set("serves")} style={{ width: 70 }} /></label>
        </div>
        <label className="sub" style={{ margin: 0 }}>Short description<input value={form.description} onChange={set("description")} /></label>
        <label className="sub" style={{ margin: 0 }}>Ingredients, largest first, with percentages for named ones<textarea rows={2} value={form.ingredientsText} onChange={set("ingredientsText")} /></label>
        <label className="sub" style={{ margin: 0 }}>Allergens<input value={form.allergens} onChange={set("allergens")} placeholder="Contains: nuts, milk" /></label>
        <label className="sub" style={{ margin: 0 }}>Storage<input value={form.storage} onChange={set("storage")} /></label>
        <label className="sub" style={{ margin: 0 }}>Cooking steps (one per line; shown on the QR page)<textarea rows={4} value={form.cookingSteps} onChange={set("cookingSteps")} /></label>
        <div className="chips">
          <button type="button" className={`chip ${form.veg ? "on" : ""}`} onClick={() => setForm({ ...form, veg: !form.veg })}>{form.veg ? "🟢 Vegetarian" : "🟤 Non-vegetarian"}</button>
          <button type="button" className={`chip ${form.active ? "on" : ""}`} onClick={() => setForm({ ...form, active: !form.active })}>On sale</button>
        </div>
        <div><button onClick={save}>Save</button> <button className="linkish" onClick={() => setForm(null)}>Cancel</button></div>
      </div>}

      {lp && label && <>
        <h2>Pack label: {lp.name}</h2>
        <div className="filters no-print">
          <label>Batch<select value={label.batchId ?? ""} onChange={e => setLabel({ ...label, batchId: e.target.value ? Number(e.target.value) : null })}>
            <option value="">Blank (write by hand)</option>{lp.batches.map(b => <option key={b.id} value={b.id}>{b.code} · use by {date(b.useBy)}</option>)}</select></label>
          <label>Country<select value={label.country} onChange={e => setLabel({ ...label, country: e.target.value as "NP" | "IN" })}><option value="NP">Nepal</option><option value="IN">India</option></select></label>
          <button onClick={() => window.print()}>Print</button>
        </div>
        <div className="label-sheet">
          {Array.from({ length: 4 }, (_, i) => <PackLabel key={i} p={lp} batch={lp.batches.find(b => b.id === label.batchId) ?? null} country={label.country} licence={licences[label.country] ?? null} />)}
        </div>
      </>}
    </>
  );
}
