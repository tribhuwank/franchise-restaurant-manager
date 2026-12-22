"use client";
import { useCallback, useEffect, useMemo, useState } from "react";
import { AREA_COLORS, LiveMap, type MapArea, type MapPin } from "@ng/ui/live-map";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Outlet = { id: number; name: string; city: string; countryCode: string; currency: string };
type Spot = { latitude: number | null; longitude: number | null };
type Zone = { id: number; name: string; fee: number; minOrder: number; minutes: number; active: boolean; sortOrder: number;
  shape: [number, number][] | null; maxKm: number | null; feePerKm: number };
type Form = { name: string; fee: string; feePerKm: string; maxKm: string; minOrder: string; minutes: string; active: boolean };

/** Road km to straight-line km on the map, the same factor the server uses. */
const ROAD = 1.4;
const toForm = (z: Zone): Form => ({ name: z.name, fee: String(z.fee), feePerKm: String(z.feePerKm), maxKm: z.maxKm == null ? "" : String(z.maxKm),
  minOrder: String(z.minOrder), minutes: String(z.minutes), active: z.active });

/** Draw each outlet's delivery areas on the map and set their charges. */
export default function AreasPage() {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [spot, setSpot] = useState<Spot | null>(null);
  const [zones, setZones] = useState<Zone[]>([]);
  const [editing, setEditing] = useState<Zone | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [draft, setDraft] = useState<[number, number][] | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  useEffect(() => { call<Outlet[]>("/api/outlets").then(o => { setOutlets(o); setOutletId(o[0]?.id ?? null); }).catch(fail); }, []);
  const load = useCallback(() => {
    if (outletId === null) return;
    call<Spot>(`/api/outlets/${outletId}/details`).then(setSpot).catch(fail);
    call<Zone[]>(`/api/outlets/${outletId}/delivery-zones`).then(setZones).catch(fail);
  }, [outletId]);
  useEffect(load, [load]);

  const outlet = outlets.find(o => o.id === outletId);
  const center = useMemo<[number, number] | undefined>(() => spot?.latitude != null && spot.longitude != null ? [spot.latitude, spot.longitude] : undefined, [spot]);
  const pins = useMemo<MapPin[]>(() => center ? [{ lat: center[0], lng: center[1], kind: "outlet", label: outlet?.name ?? "Outlet" }] : [], [center, outlet?.name]);
  const areas = useMemo<MapArea[]>(() => zones.filter(z => z.active || z.id === editing?.id).map((z, i) => {
    const mine = z.id === editing?.id;
    const maxKm = mine && form ? (form.maxKm.trim() ? Number(form.maxKm) : null) : z.maxKm;
    return { label: z.name, color: AREA_COLORS[i % AREA_COLORS.length], points: mine ? draft : z.shape, dashed: mine,
      center, radiusKm: maxKm ? maxKm / ROAD : null };
  }), [zones, editing, draft, form, center]);

  function start(z: Zone) { setEditing(z); setForm(toForm(z)); setDraft(z.shape ?? []); setMsg(null); }
  function stop() { setEditing(null); setForm(null); setDraft(null); }
  async function save() {
    if (!editing || !form || outletId === null) return;
    try {
      await call(`/api/outlets/${outletId}/delivery-zones/${editing.id}`, { method: "PUT", body: JSON.stringify({
        name: form.name, fee: Number(form.fee), feePerKm: Number(form.feePerKm || 0), maxKm: form.maxKm.trim() ? Number(form.maxKm) : null,
        minOrder: Number(form.minOrder), minutes: Number(form.minutes), active: form.active, sortOrder: editing.sortOrder,
        shape: draft && draft.length >= 3 ? draft : null, clearShape: !draft || draft.length === 0,
      }) });
      setMsg(`${form.name} saved. New orders use it.`);
      stop(); load();
    } catch (e) { fail(e); }
  }
  const set = (k: keyof Form) => (e: { target: { value: string } }) => setForm(f => f && { ...f, [k]: e.target.value });

  return (
    <>
      <PageHead title="Delivery areas" sub="Where each outlet delivers, the charge and the time."
        help={<>When a customer shares their spot on the website, the first area that contains it sets the charge and the promised time.
        An area can be a shape you draw, a furthest road distance, or both. The charge can add an amount per road km.</>} />
      <div className="filters">
        <label>Outlet
          <select value={outletId ?? ""} onChange={e => { stop(); setOutletId(Number(e.target.value)); }}>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}
          </select>
        </label>
      </div>
      {msg && <p className="err" role="status">{msg}</p>}
      {!center && spot && <p className="err">Set this outlet&apos;s position on the Outlets page first, so areas and distances can be measured from it.</p>}
      <LiveMap pins={pins} areas={areas} height={420} label="Delivery areas map"
        onPick={editing ? (lat, lng) => setDraft(d => [...(d ?? []), [Number(lat.toFixed(6)), Number(lng.toFixed(6))]]) : undefined} />
      {editing && <p className="sub">Click the map to add corners of {editing.name}, in order around the area. {draft?.length ?? 0} point{draft?.length === 1 ? "" : "s"} so far.</p>}

      <div className="scroll">
        <table>
          <thead><tr><th>Area</th><th className="num">Charge</th><th className="num">Per km</th><th className="num">Furthest</th><th className="num">Smallest order</th><th className="num">Minutes</th><th>On the map</th><th></th></tr></thead>
          <tbody>
            {zones.map(z => editing?.id === z.id && form ? (
              <tr key={z.id}>
                <td><input value={form.name} onChange={set("name")} maxLength={40} aria-label="Area name" /></td>
                <td><input type="number" min={0} value={form.fee} onChange={set("fee")} aria-label="Charge" /></td>
                <td><input type="number" min={0} value={form.feePerKm} onChange={set("feePerKm")} aria-label="Charge per km" /></td>
                <td><input type="number" min={0} step={0.5} value={form.maxKm} onChange={set("maxKm")} placeholder="km" aria-label="Furthest road km" /></td>
                <td><input type="number" min={0} value={form.minOrder} onChange={set("minOrder")} aria-label="Smallest order" /></td>
                <td><input type="number" min={5} value={form.minutes} onChange={set("minutes")} aria-label="Promised minutes" /></td>
                <td>
                  <button type="button" onClick={() => setDraft(d => (d ?? []).slice(0, -1))} disabled={!draft?.length}>Undo point</button>{" "}
                  <button type="button" onClick={() => setDraft([])} disabled={!draft?.length}>Clear</button>
                </td>
                <td><button className="primary" onClick={save} disabled={!!draft && draft.length > 0 && draft.length < 3}>Save</button> <button onClick={stop}>Cancel</button></td>
              </tr>
            ) : (
              <tr key={z.id} style={{ opacity: z.active ? 1 : 0.5 }}>
                <td><span aria-hidden style={{ display: "inline-block", width: 12, height: 12, borderRadius: 3, background: AREA_COLORS[zones.filter(x => x.active || x.id === editing?.id).indexOf(z) % AREA_COLORS.length] ?? "transparent", marginRight: 8 }} />
                  {z.name}{!z.active && " (not in use)"}</td>
                <td className="num">{outlet?.currency} {z.fee}</td>
                <td className="num">{z.feePerKm ? `${outlet?.currency} ${z.feePerKm}` : "—"}</td>
                <td className="num">{z.maxKm ? `${z.maxKm} km` : "—"}</td>
                <td className="num">{outlet?.currency} {z.minOrder}</td>
                <td className="num">{z.minutes}</td>
                <td>{z.shape ? `Shape, ${z.shape.length} points` : z.maxKm ? "Distance only" : "Not on the map"}</td>
                <td><button onClick={() => start(z)} disabled={editing !== null} aria-label={`Edit ${z.name}`}>Edit</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="sub">Areas not on the map can still be picked by the customer from the list, or by the cashier at the till. Charges per km only apply when the customer&apos;s spot is known. Outlet staff add areas on the phone app.</p>
    </>
  );
}
