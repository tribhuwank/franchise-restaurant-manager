"use client";
import { useParams } from "next/navigation";
import { useState } from "react";
import { shop } from "@/lib/shop";

/** The stop link at the end of every offer text. Asks once, so a link preview can't turn offers off by itself. */
export default function StopPage() {
  const { token } = useParams<{ token: string }>();
  const [done, setDone] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const stop = () => shop<{ phone: string }>(`/stop/${token}`, { method: "POST" }).then(r => setDone(r.phone)).catch(e => setError(e.message));
  if (done) return <><h1>You won&apos;t get offers by text any more</h1><p className="muted">Stopped for {done}. You still earn and spend points as usual.</p></>;
  return (
    <>
      <h1>Stop offers by text?</h1>
      <p className="muted">Nepali Grains won&apos;t send you offer texts again. Your points stay as they are.</p>
      {error && <p className="err">This link doesn&apos;t work any more.</p>}
      <button className="go" onClick={stop}>Stop offer texts</button>
    </>
  );
}
