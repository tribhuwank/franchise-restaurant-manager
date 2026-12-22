"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { shop } from "@/lib/shop";

type Machine = { name: string; kind: string; outlet: string; status: string; openProblem: string | null; reportedAt: string | null; nextServiceDue: string | null };

/**
 * The page the QR sticker on a kitchen machine opens. Staff standing at a broken fryer or fridge report it in two taps,
 * without signing in; the outlet's managers get a push on their phones.
 */
export default function BreakdownPage() {
  const { token } = useParams<{ token: string }>();
  const [m, setM] = useState<Machine | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [form, setForm] = useState({ description: "", urgent: false, name: "" });
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const load = useCallback(() => shop<Machine>(`/equipment/${token}`).then(setM).catch(e => setError(e.message)), [token]);
  useEffect(() => { load(); }, [load]);

  async function send(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError(null);
    try {
      await shop(`/equipment/${token}/report`, { method: "POST", body: form });
      setSent(true);
      await load();
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
    setBusy(false);
  }

  if (!m) return error ? <><h1>Sticker not recognised</h1><p className="muted">This code is old or the machine was retired. Tell your manager.</p></> : <p className="muted">Loading…</p>;
  return (
    <>
      <h1>{m.name}</h1>
      <p className="muted">{m.kind} · <BrandName /> {m.outlet}{m.nextServiceDue ? ` · next service ${new Date(m.nextServiceDue + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" })}` : ""}</p>
      {sent && <p className="card-lite" role="status">Thanks. The manager has been told. Put a &quot;Do not use&quot; sign on it if it isn&apos;t safe.</p>}
      {m.openProblem ? (
        <p className="card-lite"><b>Already reported:</b> {m.openProblem}{m.reportedAt ? `, ${new Date(m.reportedAt).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" })}` : ""}. The manager is on it.</p>
      ) : (
        <form onSubmit={send}>
          <h2>Report a problem</h2>
          <div className="chips">
            {["Not heating", "Not cooling", "Leaking", "Strange noise", "Won't turn on", "Gas smell"].map(c =>
              <button type="button" key={c} className={`chip ${form.description === c ? "on" : ""}`} onClick={() => setForm({ ...form, description: c, urgent: form.urgent || c === "Gas smell" })}>{c}</button>)}
          </div>
          <label className="field">What&apos;s wrong<textarea rows={3} required minLength={3} maxLength={400} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} /></label>
          <label className="field">Your name (optional)<input value={form.name} maxLength={60} onChange={e => setForm({ ...form, name: e.target.value })} /></label>
          <label className="field" style={{ display: "flex", gap: 8, alignItems: "center" }}>
            <input type="checkbox" checked={form.urgent} onChange={e => setForm({ ...form, urgent: e.target.checked })} style={{ width: "auto" }} />
            Urgent: food safety, gas, or the kitchen can&apos;t work without it</label>
          {error && <p className="err">{error}</p>}
          <button className="primary" disabled={busy}>{busy ? "Sending…" : "Report it"}</button>
        </form>
      )}
    </>
  );
}
