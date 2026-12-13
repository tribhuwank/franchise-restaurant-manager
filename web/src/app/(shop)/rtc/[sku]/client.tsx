"use client";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { shop } from "@/lib/shop";

type Pack = { sku: string; name: string; netQuantity: string; description: string | null; ingredientsText: string; allergens: string | null; veg: boolean;
  storage: string | null; cookingSteps: string | null; cookMinutes: number | null; serves: number | null };

/** Where the QR on a Ready to Cook pack leads: how to cook it, and what is in it. */
export default function CookingSteps() {
  const { sku } = useParams<{ sku: string }>();
  const [p, setP] = useState<Pack | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<Pack>(`/ready-to-cook/${encodeURIComponent(sku)}`).then(setP).catch(e => setError(e.message)); }, [sku]);
  if (!p) return error ? <p className="err">{error}</p> : <p className="muted">Loading…</p>;
  const steps = (p.cookingSteps ?? "").split("\n").map(s => s.trim()).filter(Boolean);
  return (
    <>
      <p className="muted">Nepali Grains · Ready to Cook</p>
      <h1>{p.name}</h1>
      <p className="muted">{p.netQuantity}{p.serves ? ` · serves ${p.serves}` : ""}{p.cookMinutes ? ` · ${p.cookMinutes} min` : ""} · {p.veg ? "Vegetarian" : "Non-vegetarian"}</p>
      {p.description && <p>{p.description}</p>}
      <div className="card">
        <h2>How to cook</h2>
        {steps.length ? <ol className="cook-steps">{steps.map((s, i) => <li key={i}>{s.replace(/^\d+[.)]\s*/, "")}</li>)}</ol> : <p className="muted">Cooking steps coming soon.</p>}
      </div>
      <div className="card">
        <h2>What&apos;s inside</h2>
        <p>{p.ingredientsText}</p>
        {p.allergens && <p><b>Allergens:</b> {p.allergens}</p>}
        {p.storage && <p className="muted">{p.storage}</p>}
      </div>
    </>
  );
}
