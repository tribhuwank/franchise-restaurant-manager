"use client";
import { useCallback, useEffect, useState } from "react";
import { call, session, SignedOut, type User } from "@ng/ui/api";
import { useOutlets } from "@ng/ui/outlets";
import { PageHead } from "@ng/ui/page-head";
import { useHas } from "@ng/ui/parts";

const ROLES = ["Manager", "TableManager", "Cashier", "Cook", "Rider", "FrontDesk", "HeadOffice"] as const;
const LABEL: Record<string, string> = { HeadOffice: "Head office", FrontDesk: "Front desk", TableManager: "Table manager" };

type Code = { userId: number; code: string; expiresAt: string };

/** Everyone who can sign in. Head office gives a one-time reset code to anyone who forgot their password. */
export default function UsersPage() {
  const [users, setUsers] = useState<User[]>([]);
  const [code, setCode] = useState<Code | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const me = typeof window === "undefined" ? null : session.get()?.user;
  const { outlets } = useOutlets();
  const has = useHas();
  const [form, setForm] = useState({ displayName: "", username: "", password: "", role: "" as (typeof ROLES)[number] | "", outletId: "" });
  const outletName = (id: number | null | undefined) => id == null ? "Head office" : outlets?.find(o => o.id === id)?.name ?? `Outlet ${id}`;

  async function add(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    const office = form.role === "HeadOffice";
    try {
      await call("/api/users", { method: "POST", body: JSON.stringify({ username: form.username.trim(), displayName: form.displayName.trim(), password: form.password,
        role: form.role, outletId: office ? null : Number(form.outletId) || null }) });
      setMsg(`Added ${form.username.trim()}. Give them the password; they choose a new one when they first sign in${office ? "" : " at /outlet"}.`);
      setForm({ displayName: "", username: "", password: "", role: "", outletId: form.outletId });
      load();
    } catch (err) { setMsg(err instanceof Error ? err.message : String(err)); }
  }
  const load = useCallback(() => { call<User[]>("/api/users").then(setUsers).catch(e => { if (!(e instanceof SignedOut)) setMsg(String(e.message ?? e)); }); }, []);
  useEffect(load, [load]);

  async function reset(u: User) {
    setMsg(null);
    try {
      const r = await call<{ code: string; expiresAt: string }>(`/api/users/${u.id}/reset-code`, { method: "POST" });
      setCode({ userId: u.id, ...r });
    } catch (e) { setMsg(e instanceof Error ? e.message : String(e)); }
  }

  async function twoStepOff(u: User) {
    setMsg(null);
    try { await call(`/api/users/${u.id}/two-step-off`, { method: "POST" }); setMsg(`Two-step sign-in is off for ${u.displayName}. They can switch it on again with their new phone.`); load(); }
    catch (e) { setMsg(e instanceof Error ? e.message : String(e)); }
  }

  const canReset = (u: User) => u.id !== me?.id && u.active !== false && (me?.role === "Owner" || u.role !== "Owner");
  return (
    <>
      <PageHead title="Users" sub="Managers and staff who can sign in."
        help={<>Add managers and staff here: outlet managers sign in at /outlet. If someone forgets their password, give them a reset code. They enter it on the sign-in screen under “Forgot password?”. It works once, for 30 minutes.</>} />
      <form className="card" onSubmit={add} style={{ display: "grid", gap: 10, gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", alignItems: "end" }}>
        <label style={{ display: "grid", gap: 4 }}>Name<input required value={form.displayName} onChange={e => setForm({ ...form, displayName: e.target.value })} placeholder="Sita Thapa" /></label>
        <label style={{ display: "grid", gap: 4 }}>Username<input required minLength={3} value={form.username} onChange={e => setForm({ ...form, username: e.target.value })} placeholder="thamel.manager" autoComplete="off" /></label>
        <label style={{ display: "grid", gap: 4 }}>First password<input required minLength={8} type="text" value={form.password} onChange={e => setForm({ ...form, password: e.target.value })} placeholder="8 characters or more" autoComplete="new-password" /></label>
        <label style={{ display: "grid", gap: 4 }}>Role<select required value={form.role} onChange={e => setForm({ ...form, role: e.target.value as typeof form.role })}><option value="" disabled>Choose their role</option>{ROLES.filter(r => r === "Rider" ? has("Online") : r !== "FrontDesk" || has("Hotel")).map(r => <option key={r} value={r}>{LABEL[r] ?? r}</option>)}</select></label>
        {form.role !== "HeadOffice" && <label style={{ display: "grid", gap: 4 }}>Outlet<select required value={form.outletId} onChange={e => setForm({ ...form, outletId: e.target.value })}>
          <option value="">Pick an outlet</option>{(outlets ?? []).map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}</select></label>}
        <button type="submit" className="primary">Add user</button>
      </form>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Name</th><th>Username</th><th>Role</th><th>Outlet</th><th>Status</th><th></th></tr></thead>
          <tbody>
            {users.map(u => (
              <tr key={u.id}>
                <td>{u.displayName}</td><td>{u.username}</td><td>{LABEL[u.role] ?? u.role}</td><td>{outletName(u.outletId)}</td>
                <td>{u.active === false ? "Disabled" : u.mustChangePassword ? "Must change password" : "Active"}{u.twoStep && ", two-step"}</td>
                <td>
                  {code?.userId === u.id
                    ? <span><span className="code">{code.code.slice(0, 4)} {code.code.slice(4)}</span> until {new Date(code.expiresAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}</span>
                    : canReset(u) && <button onClick={() => reset(u)}>Reset code</button>}
                  {u.twoStep && canReset(u) && <button onClick={() => twoStepOff(u)} title="For someone who lost their phone and recovery codes. Make sure it is really them.">Two-step off</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
