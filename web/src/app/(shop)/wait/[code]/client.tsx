"use client";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { shop } from "@/lib/shop";

type GuestWait = { outlet: string; name: string; partySize: number; status: string; position: number; quoteMinutes: number; addedAt: string };

/** A walk-in's place in line, from the link in their text. Refreshes itself. */
export default function WaitPage() {
  const { code } = useParams<{ code: string }>();
  const [w, setW] = useState<GuestWait | null>(null);
  const [now, setNow] = useState(0);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    const load = () => shop<GuestWait>(`/wait/${code}`).then(x => { setW(x); setNow(Date.now()); setError(null); }).catch(e => setError(e.message));
    load();
    const id = setInterval(load, 20_000);
    return () => clearInterval(id);
  }, [code]);

  if (!w) return error ? <><h1>Not found</h1><p className="muted">Please ask at the front desk.</p></> : <p className="muted">Loading…</p>;
  const left = Math.max(0, Math.round(w.quoteMinutes - (now - Date.parse(w.addedAt)) / 60000));
  return (
    <>
      <h1>{w.status === "Notified" ? "Your table is ready!" : w.status === "Seated" ? "Enjoy your meal" : w.status === "Left" ? "You've left the list" : "You're on the list"}</h1>
      <div className="card rows">
        <span>{w.name}, party of {w.partySize}</span>
        <span className="muted">Nepali Grains {w.outlet}</span>
        {w.status === "Waiting" && <>
          <span className="big">{w.position === 1 ? "You're next" : `${w.position - 1} part${w.position === 2 ? "y" : "ies"} ahead of you`}</span>
          <span className="muted">{left > 0 ? `About ${left} more minute${left === 1 ? "" : "s"}` : "Any minute now"}</span>
        </>}
        {w.status === "Notified" && <span className="big">Please come to the front desk.</span>}
      </div>
      <p className="muted">This page updates by itself.</p>
    </>
  );
}
