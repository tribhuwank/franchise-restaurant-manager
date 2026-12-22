"use client";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type RatingsReport = {
  from: string; to: string;
  outlets: { outletId: number; outlet: string; food: number; ratings: number }[];
  riders: { riderId: number; rider: string; outletId: number; stars: number; ratings: number }[];
  comments: { at: string; outlet: string; orderNumber: number; food: number; rider: number | null; riderName: string | null; comment: string }[];
};

const iso = (d: Date) => d.toISOString().slice(0, 10);
const daysAgo = (n: number) => { const d = new Date(); d.setDate(d.getDate() - n); return iso(d); };
const stars = (n: number) => "★".repeat(n) + "☆".repeat(5 - n);

/** What customers said about the food and the riders, from the stars on their tracking page. */
export default function RatingsPage() {
  const [from, setFrom] = useState(daysAgo(29));
  const [to, setTo] = useState(daysAgo(0));
  const [r, setR] = useState<RatingsReport | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => {
    call<RatingsReport>(`/api/reports/ratings?from=${from}&to=${to}`)
      .then(x => { setR(x); setError(null); }).catch(e => { if (!(e instanceof SignedOut)) setError(String(e.message ?? e)); });
  }, [from, to]);
  useEffect(load, [load]);
  const outletName = (id: number) => r?.outlets.find(o => o.outletId === id)?.outlet ?? "";

  return (
    <>
      <PageHead title="Ratings" sub={<>Stars customers gave on their tracking page after their order arrived.</>} />
      <div className="filters">
        <label>From <input type="date" value={from} max={to} onChange={e => setFrom(e.target.value)} /></label>
        <label>To <input type="date" value={to} min={from} onChange={e => setTo(e.target.value)} /></label>
      </div>
      {error && <p className="err">{error}</p>}
      {r && <>
        <h2>Food, by outlet</h2>
        {r.outlets.length === 0 ? <p className="muted">No ratings in these dates yet.</p> : (
          <table>
            <thead><tr><th>Outlet</th><th className="num">Average stars</th><th className="num">Ratings</th></tr></thead>
            <tbody>{r.outlets.map(o => <tr key={o.outletId}><td>{o.outlet}</td><td className="num">{o.food.toFixed(1)}</td><td className="num">{o.ratings}</td></tr>)}</tbody>
          </table>
        )}
        <h2>Riders</h2>
        {r.riders.length === 0 ? <p className="muted">No rider ratings in these dates yet.</p> : (
          <table>
            <thead><tr><th>Rider</th><th>Outlet</th><th className="num">Average stars</th><th className="num">Ratings</th></tr></thead>
            <tbody>{r.riders.map(x => <tr key={x.riderId}><td>{x.rider}</td><td>{outletName(x.outletId)}</td><td className="num">{x.stars.toFixed(1)}</td><td className="num">{x.ratings}</td></tr>)}</tbody>
          </table>
        )}
        <h2>Latest comments</h2>
        {r.comments.length === 0 ? <p className="muted">No comments in these dates yet.</p> : (
          <table>
            <thead><tr><th>When</th><th>Outlet</th><th>Order</th><th>Food</th><th>Rider</th><th>Comment</th></tr></thead>
            <tbody>{r.comments.map((c, i) => (
              <tr key={i}>
                <td>{new Date(c.at).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })}</td>
                <td>{c.outlet}</td><td>#{c.orderNumber}</td>
                <td aria-label={`${c.food} stars`}>{stars(c.food)}</td>
                <td>{c.rider ? <span aria-label={`${c.rider} stars`}>{c.riderName ? `${c.riderName} ` : ""}{stars(c.rider)}</span> : "—"}</td>
                <td>{c.comment}</td>
              </tr>
            ))}</tbody>
          </table>
        )}
      </>}
    </>
  );
}
