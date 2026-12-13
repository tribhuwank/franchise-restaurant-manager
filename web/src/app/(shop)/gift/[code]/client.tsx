"use client";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { shop } from "@/lib/shop";

type Balance = { code: string; currency: string; balance: number; status: string; expiresOn: string | null; usable: boolean; problem: string | null };
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;

/** A gift card's balance, from the link in its text. Only the code is needed. */
export default function GiftPage() {
  const { code } = useParams<{ code: string }>();
  const [b, setB] = useState<Balance | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<Balance>(`/gift-cards/${encodeURIComponent(code)}`).then(setB).catch(e => setError(e.message)); }, [code]);

  if (!b) return error ? <><h1>Card not found</h1><p className="muted">Check the code on your card or text, or ask at any Nepali Grains.</p></> : <p className="muted">Loading…</p>;
  return (
    <>
      <h1>Your gift card</h1>
      <div className="card rows gift-card">
        <span className="muted">Nepali Grains gift card</span>
        <span className="big">{amt(b.balance, b.currency)}</span>
        <span>left to spend</span>
        <span className="muted" style={{ letterSpacing: 1 }}>{b.code}</span>
      </div>
      <p className={b.usable ? "muted" : "err"}>{b.usable ? `Show this code when you pay at any Nepali Grains in ${b.currency === "NPR" ? "Nepal" : "India"}.${b.expiresOn ? ` Use by ${b.expiresOn}.` : ""}` : b.problem}</p>
    </>
  );
}
