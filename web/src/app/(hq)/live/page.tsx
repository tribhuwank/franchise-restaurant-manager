"use client";
import { useCallback, useEffect, useState } from "react";
import { LiveMap, type MapPin } from "@/components/live-map";
import { call, SignedOut } from "@/lib/api";

type DeliveryMap = {
  outlets: { id: number; name: string; city: string; latitude: number | null; longitude: number | null }[];
  riders: { userId: number; name: string; outletId: number; latitude: number; longitude: number; at: string; active: number }[];
  drops: { orderNumber: number; outletId: number; status: string; address: string; latitude: number; longitude: number; riderName: string | null }[];
};
const STATUS: Record<string, string> = { Waiting: "waiting for a rider", Assigned: "rider going to the kitchen", OnTheWay: "on the way" };

/** Riders and open deliveries on a map, refreshed every 15 seconds. */
export default function LivePage() {
  const [data, setData] = useState<DeliveryMap | null>(null);
  const [outlet, setOutlet] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(0);
  const load = useCallback(() => {
    call<DeliveryMap>(`/api/delivery-map${outlet ? `?outletId=${outlet}` : ""}`).then(d => { setData(d); setNow(Date.now()); setError(null); })
      .catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [outlet]);
  useEffect(() => { load(); const id = setInterval(load, 15_000); return () => clearInterval(id); }, [load]);

  const pins: MapPin[] = data ? [
    ...data.outlets.filter(o => o.latitude != null && o.longitude != null).map(o => ({ lat: o.latitude!, lng: o.longitude!, kind: "outlet" as const, label: `${o.name}, ${o.city}` })),
    ...data.drops.map(d => ({ lat: d.latitude, lng: d.longitude, kind: "drop" as const, label: `#${d.orderNumber} · ${STATUS[d.status] ?? d.status}` })),
    ...data.riders.map(r => ({ lat: r.latitude, lng: r.longitude, kind: "rider" as const, label: `${r.name} · ${r.active ? `${r.active} on the go` : "free"}` })),
  ] : [];
  const ago = (iso: string) => Math.max(0, Math.round((now - Date.parse(iso)) / 60_000));

  return (
    <>
      <h1>Live delivery map</h1>
      <p className="sub">Riders show while their app is open and shared a position in the last 10 minutes. Homes show when the customer shared their location.</p>
      <div style={{ display: "flex", gap: 8, flexWrap: "wrap", margin: "12px 0" }}>
        <button className={outlet === null ? "pri" : ""} onClick={() => setOutlet(null)}>All outlets</button>
        {data && !outlet && data.outlets.map(o => <button key={o.id} onClick={() => setOutlet(o.id)}>{o.name}</button>)}
      </div>
      {error && <p className="err">{error}</p>}
      <LiveMap pins={pins} height={460} />
      {data && (
        <div className="scroll" style={{ marginTop: 16 }}>
          <table>
            <thead><tr><th>Rider</th><th>Outlet</th><th className="num">Deliveries on the go</th><th className="num">Last seen</th></tr></thead>
            <tbody>
              {data.riders.length === 0 && <tr><td colSpan={4} className="sub">No rider has shared a position in the last 10 minutes.</td></tr>}
              {data.riders.map(r => (
                <tr key={r.userId}><td>{r.name}</td><td>{data.outlets.find(o => o.id === r.outletId)?.name}</td>
                  <td className="num">{r.active}</td><td className="num">{ago(r.at) === 0 ? "just now" : `${ago(r.at)} min ago`}</td></tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}
