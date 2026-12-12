"use client";
import { useCallback, useEffect, useState, type ChangeEvent } from "react";
import { Dish3D } from "@/components/dish-3d";
import { API_URL, call, session, SignedOut } from "@/lib/api";

type Ar = { menuItemId: number; name: string; enabled: boolean; modelUrl: string | null; sizeCm: number | null;
  aroma: string | null; taste: string | null; spice: number | null; portion: string | null };
type Upload = { ar: Ar; meshes: number; bytes: number; warnings: string[] };
const HEAT = ["Mild", "A little heat", "Hot", "Very hot"];

/** Turns ordinary menu items into AR dishes: a 3D model customers place on their table, plus aroma and taste notes. */
export default function ArMenuPage() {
  const [items, setItems] = useState<Ar[]>([]);
  const [open, setOpen] = useState<Ar | null>(null);
  const [notes, setNotes] = useState({ aroma: "", taste: "", spice: "", portion: "" });
  const [check, setCheck] = useState<Upload | null>(null);
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => { call<Ar[]>("/api/menu/ar").then(setItems).catch(fail); }, []);
  useEffect(load, [load]);

  function pick(a: Ar) {
    setOpen(a); setCheck(null); setMsg(null);
    setNotes({ aroma: a.aroma ?? "", taste: a.taste ?? "", spice: a.spice == null ? "" : String(a.spice), portion: a.portion ?? "" });
  }
  async function upload(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file || !open) return;
    setBusy(true); setMsg(null);
    try {
      const form = new FormData();
      form.append("file", file);
      const res = await fetch(`${API_URL}/api/menu/${open.menuItemId}/ar/model`, { method: "POST", body: form, headers: { Authorization: `Bearer ${session.get()?.token ?? ""}` } });
      const body = await res.json();
      if (!res.ok) throw new Error(body.errors ? Object.values(body.errors as Record<string, string[]>).flat()[0] : "Upload failed.");
      setCheck(body as Upload); setOpen((body as Upload).ar); load();
    } catch (err) { fail(err); } finally { setBusy(false); e.target.value = ""; }
  }
  async function save(enabled: boolean) {
    if (!open) return;
    try {
      const a = await call<Ar>(`/api/menu/${open.menuItemId}/ar`, { method: "PUT", body: JSON.stringify({ enabled, aroma: notes.aroma, taste: notes.taste,
        spice: notes.spice === "" ? null : Number(notes.spice), portion: notes.portion }) });
      setOpen(a); setMsg(enabled ? `${a.name} now shows in AR on the ordering website.` : `${a.name} saved.`); load();
    } catch (e) { fail(e); }
  }
  async function remove() {
    if (!open || !window.confirm(`Remove the 3D model of ${open.name}? It stops showing in AR.`)) return;
    try { setOpen(await call<Ar>(`/api/menu/${open.menuItemId}/ar/model`, { method: "DELETE" })); setCheck(null); load(); } catch (e) { fail(e); }
  }

  return (
    <>
      <h1>AR menu</h1>
      <p className="sub">Customers tap &ldquo;View on your table&rdquo; on the ordering website to see a dish life-size through their phone camera, on Android and iPhone, with no app.
        For each dish, upload a 3D model (.glb, in metres, under 15 MB) and describe its aroma and taste. To make a model, scan a plated dish with a phone 3D-scanning app
        (for example Polycam, or Apple&apos;s Object Capture on a Mac) and export it as .glb.</p>
      {msg && <p className="err" role="status">{msg}</p>}
      <div className="ar-grid" style={{ display: "grid", gridTemplateColumns: "minmax(240px, 1fr) 2fr", gap: 24, alignItems: "start" }}>
        <table>
          <thead><tr><th>Dish</th><th>AR</th></tr></thead>
          <tbody>{items.map(a => (
            <tr key={a.menuItemId} onClick={() => pick(a)} style={{ cursor: "pointer", background: open?.menuItemId === a.menuItemId ? "var(--soft, #f6efe4)" : undefined }}>
              <td><button className="link" onClick={() => pick(a)} style={{ background: "none", border: 0, padding: 0, font: "inherit", cursor: "pointer", textAlign: "left" }}>{a.name}</button></td>
              <td>{a.enabled ? "✓ Showing" : a.modelUrl ? "Model, not showing" : "—"}</td>
            </tr>
          ))}</tbody>
        </table>
        {open ? (
          <section className="ar-panel" aria-label={`AR for ${open.name}`}>
            <h2 style={{ marginTop: 0 }}>{open.name}</h2>
            {open.modelUrl ? <Dish3D key={open.modelUrl} src={API_URL + open.modelUrl} alt={`3D model of ${open.name}`} height={300} />
              : <div className="dish-3d" style={{ height: 160 }}><span className="muted">No 3D model yet</span></div>}
            {open.modelUrl && <p className="sub">About {open.sizeCm ?? "?"} cm across, shown at this size on the customer&apos;s table.</p>}
            {check && <p className="sub">Checked: {check.bytes < 1048576 ? `${Math.round(check.bytes / 1024)} KB` : `${(check.bytes / 1048576).toFixed(1)} MB`}, {check.meshes} part{check.meshes === 1 ? "" : "s"}.
              {check.warnings.length ? ` ⚠ ${check.warnings.join(" ")}` : " Ready for phones."}</p>}
            <p>
              <label className="primary" style={{ display: "inline-block", cursor: "pointer" }}>
                {busy ? "Checking…" : open.modelUrl ? "Replace the 3D model" : "Upload a 3D model (.glb)"}
                <input type="file" accept=".glb,model/gltf-binary" onChange={upload} disabled={busy} style={{ display: "none" }} />
              </label>{" "}
              {open.modelUrl && <button onClick={remove}>Remove model</button>}
            </p>
            <label className="field">Aroma<input value={notes.aroma} maxLength={200} onChange={e => setNotes({ ...notes, aroma: e.target.value })} placeholder="Ghee, cumin and toasted millet" /></label>
            <label className="field">Taste<input value={notes.taste} maxLength={200} onChange={e => setNotes({ ...notes, taste: e.target.value })} placeholder="Earthy, nutty and buttery" /></label>
            <label className="field">Heat
              <select value={notes.spice} onChange={e => setNotes({ ...notes, spice: e.target.value })}>
                <option value="">Not shown</option>{HEAT.map((h, i) => <option key={h} value={i}>{h}</option>)}
              </select>
            </label>
            <label className="field">Portion<input value={notes.portion} maxLength={80} onChange={e => setNotes({ ...notes, portion: e.target.value })} placeholder="Serves one, about 350 g" /></label>
            <p>
              <button className="primary" onClick={() => save(true)} disabled={!open.modelUrl}>Save and show in AR</button>{" "}
              <button onClick={() => save(false)}>{open.enabled ? "Save and hide from AR" : "Save notes"}</button>
            </p>
          </section>
        ) : <p className="sub">Pick a dish to give it a 3D model.</p>}
      </div>
    </>
  );
}
