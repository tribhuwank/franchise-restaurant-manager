"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { useHas } from "@ng/ui/parts";

type Outlet = { id: number; name: string; city: string; countryCode: string };
type Details = Outlet & { legalName: string | null; address: string | null; taxRegistration: string | null; foodLicence: string | null; receiptFooter: string | null;
  region: string | null; phone: string | null; onlineOrdering: boolean; latitude: number | null; longitude: number | null };
const FIELDS: [keyof Details, string, string][] = [
  ["phone", "Phone for customers", "Shown on the customer tracking page"],
  ["address", "Address", "Printed on receipts and invoices, and shown on the ordering website"],
  ["legalName", "Registered business name", "Printed on receipts and tax invoices"],
  ["taxRegistration", "GSTIN / PAN-VAT number", ""],
  ["foodLicence", "Food licence number", "FSSAI in India, the food department's licence in Nepal. Printed on receipts and shown on the ordering website"],
  ["region", "State or province", "In India this is the place of supply on tax invoices"],
  ["receiptFooter", "Receipt footer", "For example: Thank you for eating with us"],
];
/** "27.7154, 85.3123" as copied from a map app. */
const parseSpot = (s: string) => { const m = s.match(/^\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*$/); return m ? { latitude: Number(m[1]), longitude: Number(m[2]) } : null; };

/** The details printed on receipts and shown to customers, per outlet. */
export default function OutletsPage() {
  const [list, setList] = useState<Details[]>([]);
  const [editing, setEditing] = useState<Details | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const online = useHas()("Online");
  const [spot, setSpot] = useState("");
  const load = useCallback(() => {
    call<Outlet[]>("/api/outlets")
      .then(outlets => Promise.all(outlets.map(o => call<Details>(`/api/outlets/${o.id}/details`))))
      .then(setList)
      .catch(e => { if (!(e instanceof SignedOut)) setMsg(String(e.message ?? e)); });
  }, []);
  useEffect(load, [load]);

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!editing) return;
    setMsg(null);
    try {
      const pos = spot.trim() ? parseSpot(spot) : null;
      if (spot.trim() && !pos) { setMsg("Enter the position as latitude, longitude, for example 27.7154, 85.3123."); return; }
      const body = { ...Object.fromEntries(FIELDS.map(([k]) => [k, (editing[k] as string | null) ?? ""])), ...(pos ?? {}) };
      await call(`/api/outlets/${editing.id}/details`, { method: "PUT", body: JSON.stringify(body) });
      setMsg(`Saved ${editing.name}.`);
      setEditing(null);
      load();
    } catch (err) { setMsg(err instanceof Error ? err.message : String(err)); }
  }

  return (
    <>
      <PageHead title="Outlets" sub="Contact and tax details for each outlet."
        help={<>Contact and tax details for each outlet.{online && " Managers open or pause website orders from the phone app."}</>} />
      {msg && <p className={msg.startsWith("Saved") ? "sub" : "err"}>{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th>Phone</th><th>Address</th>{online && <th>Website orders</th>}<th></th></tr></thead>
          <tbody>
            {list.map(o => (
              <tr key={o.id}>
                <td>{o.name}, {o.city}</td><td>{o.phone ?? "—"}</td><td>{o.address ?? "—"}</td>
                {online && <td>{o.onlineOrdering ? "Open" : "Paused"}</td>}
                <td><button className="linkish" onClick={() => { setEditing(o); setSpot(o.latitude != null ? `${o.latitude}, ${o.longitude}` : ""); }}>Edit</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {editing && (
        <form onSubmit={save} style={{ marginTop: 24, maxWidth: 560 }}>
          <h2>{editing.name}, {editing.city}</h2>
          {FIELDS.map(([k, label, hint]) => (
            <label key={k} style={{ display: "grid", gap: 4, margin: "12px 0" }}>
              <b>{label}</b>
              <input style={{ width: "100%" }} value={(editing[k] as string | null) ?? ""} onChange={e => setEditing({ ...editing, [k]: e.target.value })} />
              {hint && <small className="sub">{hint}</small>}
            </label>
          ))}
          <label style={{ display: "grid", gap: 4, margin: "12px 0" }}>
            <b>Position on the map</b>
            <input style={{ width: "100%" }} value={spot} onChange={e => setSpot(e.target.value)} placeholder="27.7154, 85.3123" />
            <small className="sub">Latitude, longitude. In Google Maps, long-press the outlet and copy the numbers.</small>
          </label>
          <div style={{ display: "flex", gap: 8 }}><button className="pri">Save</button><button type="button" onClick={() => setEditing(null)}>Cancel</button></div>
        </form>
      )}
    </>
  );
}
