"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { awayFrom, whereAmI, type Spot } from "@ng/ui/arrival";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, money, PageHead, Pill, Sheet, time, Toggle, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useAccount } from "@ng/ui/gate";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Ride = { id: number; orderNumber: number; orderStatus: string; items: string; total: number; currency: string; customerName: string | null; phone: string; address: string; note: string | null;
  status: "Waiting" | "Assigned" | "OnTheWay" | "Delivered" | "Failed"; riderId: number | null; cashToCollect: number; promisedMinutes: number; createdAt: string; finishedAt: string | null;
  failReason: string | null; latitude: number | null; longitude: number | null; deliverWithin: number };
type Pay = { riders: { total: number; cashHeld: number; todayDeliveries: number; todayTotal: number }[] };
const NO_PIN_REASONS = ["Handed over at the address", "Customer met me somewhere else"];
const AWAY_REASONS = ["Customer met me somewhere else", "Map place is wrong", "Phone location isn't working"];
const REASONS = ["Nobody home", "Wrong address", "Customer refused it"];

/** The rider's dashboard: on or off duty, the deliveries to pick up and drop off, the cash they hold and what they earned today. */
export default function RidesPage() {
  const scope = useOutletScope();
  const me = useAccount()?.user.id;
  const url = `/api/outlets/${scope.outletId}`;
  const on = !!scope.outletId;
  const toast = useToast();
  const rides = useLoad<Ride[]>(on ? `${url}/deliveries` : null, 15_000);
  const duty = useLoad<{ onDuty: boolean }>(on ? `${url}/duty` : null, 60_000);
  const pay = useLoad<Pay>(on ? `${url}/rider-pay` : null, 60_000);
  const [drop, setDrop] = useState<Ride | null>(null);
  const [cash, setCash] = useState("");
  const [fail, setFail] = useState<Ride | null>(null);
  /** Marking delivered: where the phone is, and why the rider needs a reason, if they do. */
  const [away, setAway] = useState<{ ride: Ride; at: Spot | null; why: string } | null>(null);
  const [reason, setReason] = useState("");
  const [proof, setProof] = useState<{ latitude?: number; longitude?: number; reason?: string }>({});
  const [busy, setBusy] = useState(false);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask your manager to set it.</p>;
  if (!rides.data) return rides.error ? <p className="err">{rides.error}</p> : <Loading what="Loading your deliveries" />;

  const act = async (r: Ride, what: string, body: object, done: string) => {
    setBusy(true);
    try { await call(`${url}/deliveries/${r.id}/${what}`, { method: "POST", body: JSON.stringify(body) }); toast.show(done); setDrop(null); setFail(null); setAway(null); await Promise.all([rides.reload(), pay.reload()]); }
    catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  // At the customer's address it goes straight through; anywhere else the rider first says why.
  const finish = (r: Ride, p: typeof proof) => {
    setAway(null);
    setProof(p);
    if (r.cashToCollect > 0) { setDrop(r); setCash(String(r.cashToCollect)); } else act(r, "delivered", p, "Delivered");
  };
  const arrive = async (r: Ride) => {
    setBusy(true);
    const at = r.deliverWithin && r.latitude !== null ? await whereAmI() : null;
    setBusy(false);
    const why = awayFrom(r, at);
    if (why) { setReason(""); setAway({ ride: r, at, why }); } else finish(r, { ...at });
  };
  const setDuty = (go: boolean) => call(`${url}/duty`, { method: "PUT", body: JSON.stringify({ onDuty: go }) }).then(() => { duty.reload(); rides.reload(); toast.show(go ? "You are on duty" : "You are off duty"); }).catch(toast.fail);
  const mine = rides.data.filter(r => r.riderId === me), open = mine.filter(r => !r.finishedAt).sort((a, b) => Number(b.status === "OnTheWay") - Number(a.status === "OnTheWay"));
  const free = rides.data.filter(r => r.status === "Waiting"), done = mine.filter(r => r.finishedAt);
  const cur = scope.outlet?.countryCode === "IN" ? "INR" : "NPR", p = pay.data?.riders[0];
  const map = (r: Ride) => r.latitude !== null && r.longitude !== null ? `https://www.google.com/maps/dir/?api=1&destination=${r.latitude},${r.longitude}&travelmode=two-wheeler`
    : `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(r.address)}`;

  return (
    <>
      <PageHead title="My deliveries" sub="Pick up, drop off, and the cash you carry." />
      <section className="o-card"><Toggle on={!!duty.data?.onDuty} disabled={!duty.data} label={duty.data?.onDuty ? "On duty" : "Off duty"} help="On duty, the outlet can give you deliveries. The phone app also shows customers where you are on the map." onChange={setDuty} /></section>
      <div className="o-kpis">
        <div><span>To deliver</span><b>{open.length}</b><small>{free.length} without a rider</small></div>
        <div className="good"><span>Delivered today</span><b>{p?.todayDeliveries ?? done.filter(r => r.status === "Delivered").length}</b></div>
        <div><span>Earned today</span><b>{money(p?.todayTotal, cur)}</b><small>{money(p?.total, cur)} still to be paid to you</small></div>
        <div className={p?.cashHeld ? "bad" : ""}><span>Cash to hand in</span><b>{money(p?.cashHeld, cur)}</b><small>give it to your manager</small></div>
      </div>
      <section className="o-card">
        <div className="o-card-head"><h2>Now</h2></div>
        {open.length === 0 ? <Empty icon="Bike" title="Nothing to deliver">{duty.data?.onDuty ? "New deliveries show here by themselves." : "Go on duty to get deliveries."}</Empty> : (
          <div className="o-grid">{open.map(r => {
            const late = minsAgo(r.createdAt) - r.promisedMinutes, cooked = r.orderStatus === "Ready" || r.orderStatus === "Served";
            return (
              <article key={r.id} className={`o-item${late > 0 ? " urgent" : ""}`} style={{ display: "grid", gap: 10 }}>
                <div><b>#{r.orderNumber} · {r.customerName ?? "Customer"}</b><small>{r.items}</small>
                  <p style={{ margin: "6px 0", fontWeight: 600 }}>{r.address}{r.note ? `. ${r.note}` : ""}</p>
                  <small>{r.cashToCollect > 0 ? `Collect ${money(r.cashToCollect, r.currency)} in cash` : "Already paid"} · {late > 0 ? `${late} min late` : `due in ${-late} min`}</small></div>
                <div className="o-head-actions">
                  {r.status === "Assigned" && <button type="button" className="o-btn primary" disabled={busy || !cooked} onClick={() => act(r, "pickup", {}, "Picked up")}>{cooked ? "Picked up" : "Kitchen is cooking"}</button>}
                  {r.status === "OnTheWay" && <button type="button" className="o-btn primary" disabled={busy} onClick={() => arrive(r)}>Delivered</button>}
                  <a className="o-btn" href={map(r)} target="_blank" rel="noreferrer"><Icon name="MapPin" size={16} />Directions</a>
                  <a className="o-btn" href={`tel:${r.phone}`}><Icon name="Phone" size={16} />Call</a>
                  {r.status === "Assigned" && <button type="button" className="o-btn" disabled={busy} onClick={() => act(r, "decline", {}, "Handed back")}>Hand back</button>}
                  {r.status === "OnTheWay" && <button type="button" className="o-btn" onClick={() => setFail(r)}>Couldn&apos;t deliver</button>}
                </div>
              </article>);
          })}</div>
        )}
      </section>
      {free.length > 0 && (
        <section className="o-card">
          <div className="o-card-head"><h2>Waiting for a rider</h2></div>
          <div className="o-list">{free.map(r => (
            <div key={r.id} className="o-item"><span className="o-avatar">#{String(r.orderNumber).slice(-3)}</span>
              <div><b>{r.address}</b><small>{r.cashToCollect > 0 ? `${money(r.cashToCollect, r.currency)} cash` : "Paid"} · kitchen: {r.orderStatus}</small></div>
              <button type="button" className="o-btn small primary" disabled={busy} onClick={() => act(r, "assign", {}, "It's yours")}>Take it</button></div>
          ))}</div>
        </section>
      )}
      {done.length > 0 && (
        <section className="o-card">
          <div className="o-card-head"><h2>Finished today</h2></div>
          <div className="o-list">{done.map(r => (
            <div key={r.id} className="o-item"><div><b>#{r.orderNumber} · {r.address}</b><small>{time(r.finishedAt!)}{r.failReason ? ` · ${r.failReason}` : ""}</small></div><Pill tone={r.status === "Delivered" ? "ok" : "bad"}>{r.status === "Delivered" ? "Delivered" : "Not delivered"}</Pill></div>
          ))}</div>
        </section>
      )}
      {drop && (
        <Sheet title={`Cash for order #${drop.orderNumber}`} onClose={() => setDrop(null)}>
          <div className="o-form">
            <label>Cash you collected<input inputMode="decimal" value={cash} onChange={e => setCash(e.target.value)} /><span className="hint">The bill is {money(drop.cashToCollect, drop.currency)}.</span></label>
            <button type="button" className="o-btn primary big" disabled={busy || cash.trim() === "" || !(Number(cash) >= 0)} onClick={() => act(drop, "delivered", { ...proof, cashCollected: Number(cash) }, "Delivered")}>Delivered</button>
          </div>
        </Sheet>
      )}
      {away && (
        <Sheet title={away.ride.latitude === null ? `Delivered #${away.ride.orderNumber}` : `Not at the address for #${away.ride.orderNumber}?`} onClose={() => setAway(null)}>
          <div className="o-form">
            <p>{away.why} {away.ride.latitude === null ? "Say how you handed it over. Your manager sees it." : "Mark it delivered at the customer's address, or say why you can't. Your manager sees the reason."}</p>
            {(away.ride.latitude === null ? NO_PIN_REASONS : AWAY_REASONS).map(x => <button key={x} type="button" className={`o-btn big${reason === x ? " primary" : ""}`} aria-pressed={reason === x} onClick={() => setReason(x)}>{x}</button>)}
            <label>Reason<input value={reason} maxLength={200} onChange={e => setReason(e.target.value)} /></label>
            <button type="button" className="o-btn primary big" disabled={busy || !reason.trim()} onClick={() => finish(away.ride, { ...away.at, reason: reason.trim() })}>Continue</button>
            {away.ride.latitude !== null && <button type="button" className="o-btn big" disabled={busy} onClick={() => arrive(away.ride)}>Check my position again</button>}
          </div>
        </Sheet>
      )}
      {fail && (
        <Sheet title={`Why couldn't you deliver #${fail.orderNumber}?`} onClose={() => setFail(null)}>
          <div className="o-form">{REASONS.map(x => <button key={x} type="button" className="o-btn big" disabled={busy} onClick={() => act(fail, "failed", { reason: x }, "Take the food back to the outlet")}>{x}</button>)}</div>
        </Sheet>
      )}
      {toast.node}
    </>
  );
}
