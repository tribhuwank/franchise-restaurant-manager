"use client";
import { useCallback, useEffect, useState } from "react";
import { call, session, SignedOut } from "@ng/ui/api";
import { useOutlets } from "@ng/ui/outlets";
import { PageHead } from "@ng/ui/page-head";

type Program = { id: number; name: string; role: string; outletId: number | null; active: boolean; createdAt: string; lastUsedAt: string | null; hint: string };
const ROLES: Record<string, string> = {
  Cashier: "Take orders and payments", Manager: "Everything at the outlet", TableManager: "Tables and their orders", FrontDesk: "Hotel desk", HeadOffice: "Every outlet and head office",
};
const day = (d: string) => new Date(d).toLocaleString([], { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

/** Keys for other software that uses this app's modules, such as a booking system or an online shop. */
export default function ConnectionsPage() {
  const [programs, setPrograms] = useState<Program[]>([]);
  const [made, setMade] = useState<{ key: string; name: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [asking, setAsking] = useState<number | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [form, setForm] = useState({ name: "", role: "Cashier", outletId: "" });
  const owner = typeof window !== "undefined" && session.get()?.user.role === "Owner";
  const { outlets } = useOutlets();
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => { call<Program[]>("/api/program-keys").then(setPrograms).catch(fail); }, []);
  useEffect(load, [load]);

  async function add(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      const r = await call<{ key: string }>("/api/program-keys", { method: "POST", body: JSON.stringify({ name: form.name.trim(), role: form.role, outletId: form.role === "HeadOffice" ? null : Number(form.outletId) || null }) });
      setMade({ key: r.key, name: form.name.trim() });
      setCopied(false);
      setForm({ ...form, name: "" });
      load();
    } catch (err) { fail(err); }
  }
  async function stop(p: Program) {
    setMsg(null);
    try { await call(`/api/program-keys/${p.id}`, { method: "DELETE" }); setAsking(null); load(); } catch (e) { fail(e); }
  }

  return (
    <>
      <PageHead title="Other software" sub="Let another program use orders, stock, hotel or reports here."
        help={<>Each program gets its own key, which its developer puts into it. A key can do what its job allows and nothing more: it never reaches users, passwords, other keys or the full data download. What it changes shows in the audit log under its name. Your developer finds every address it can call at /api/openapi.json on your server, with the key.</>} />
      <form className="card" onSubmit={add} style={{ display: "grid", gap: 10, gridTemplateColumns: "repeat(auto-fit, minmax(190px, 1fr))", alignItems: "end" }}>
        <label style={{ display: "grid", gap: 4 }}>Program<input required minLength={2} maxLength={60} value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} placeholder="Hotel booking system" autoComplete="off" /></label>
        <label style={{ display: "grid", gap: 4 }}>What it may do<select value={form.role} onChange={e => setForm({ ...form, role: e.target.value })}>
          {Object.entries(ROLES).filter(([r]) => owner || r !== "HeadOffice").map(([r, label]) => <option key={r} value={r}>{label}</option>)}</select></label>
        {form.role !== "HeadOffice" && <label style={{ display: "grid", gap: 4 }}>Outlet<select required value={form.outletId} onChange={e => setForm({ ...form, outletId: e.target.value })}>
          <option value="">Pick an outlet</option>{(outlets ?? []).map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}</select></label>}
        <button type="submit" className="primary">Make a key</button>
      </form>
      {msg && <p className="err">{msg}</p>}
      {made && (
        <div className="card" style={{ marginTop: 12 }} role="status">
          <p style={{ margin: "0 0 8px" }}><b>Key for {made.name}.</b> Copy it now: it isn&apos;t shown again. Anyone who has it can do what the program can, so don&apos;t send it by chat or put it in a web page.</p>
          <p style={{ margin: "0 0 10px", overflowWrap: "anywhere" }}><code>{made.key}</code></p>
          <button type="button" onClick={() => navigator.clipboard.writeText(made.key).then(() => setCopied(true)).catch(() => setMsg("Couldn't copy it. Select the key and copy it yourself."))}>{copied ? "Copied" : "Copy"}</button>{" "}
          <button type="button" onClick={() => setMade(null)}>I&apos;ve saved it</button>
        </div>
      )}
      <div className="scroll">
        <table>
          <thead><tr><th>Program</th><th>May do</th><th>Outlet</th><th>Key</th><th>Last used</th><th>Status</th></tr></thead>
          <tbody>
            {programs.length === 0 && <tr><td colSpan={6} className="sub">No other software is connected.</td></tr>}
            {programs.map(p => (
              <tr key={p.id} style={p.active ? undefined : { opacity: .65 }}>
                <td>{p.name}<br /><small className="sub">since {day(p.createdAt)}</small></td>
                <td>{ROLES[p.role] ?? p.role}</td>
                <td>{p.outletId == null ? "All" : outlets?.find(o => o.id === p.outletId)?.name ?? `Outlet ${p.outletId}`}</td>
                <td>…{p.hint}</td>
                <td>{p.lastUsedAt ? day(p.lastUsedAt) : "Never"}</td>
                <td>{!p.active ? "Stopped" : asking === p.id
                  ? <><button onClick={() => stop(p)} style={{ color: "var(--bad)" }}>Stop it for good</button> <button onClick={() => setAsking(null)}>Keep</button></>
                  : (owner || p.role !== "HeadOffice") ? <button onClick={() => setAsking(p.id)} aria-label={`Stop ${p.name}`}>Stop</button> : "Active"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
