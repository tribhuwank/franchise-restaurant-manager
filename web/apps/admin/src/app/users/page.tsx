"use client";
import { useCallback, useEffect, useState } from "react";
import { call, session, SignedOut, type User } from "@ng/ui/api";

type Code = { userId: number; code: string; expiresAt: string };

/** Everyone who can sign in. Head office gives a one-time reset code to anyone who forgot their password. */
export default function UsersPage() {
  const [users, setUsers] = useState<User[]>([]);
  const [code, setCode] = useState<Code | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const me = typeof window === "undefined" ? null : session.get()?.user;
  const load = useCallback(() => { call<User[]>("/api/users").then(setUsers).catch(e => { if (!(e instanceof SignedOut)) setMsg(String(e.message ?? e)); }); }, []);
  useEffect(load, [load]);

  async function reset(u: User) {
    setMsg(null);
    try {
      const r = await call<{ code: string; expiresAt: string }>(`/api/users/${u.id}/reset-code`, { method: "POST" });
      setCode({ userId: u.id, ...r });
    } catch (e) { setMsg(e instanceof Error ? e.message : String(e)); }
  }

  const canReset = (u: User) => u.id !== me?.id && u.active !== false && (me?.role === "Owner" || u.role !== "Owner");
  return (
    <>
      <h1>Users</h1>
      <p className="sub">If someone forgets their password, give them a reset code. They enter it on the sign-in screen under “Forgot password?”. It works once, for 30 minutes.</p>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Name</th><th>Username</th><th>Role</th><th>Outlet</th><th>Status</th><th></th></tr></thead>
          <tbody>
            {users.map(u => (
              <tr key={u.id}>
                <td>{u.displayName}</td><td>{u.username}</td><td>{u.role}</td><td>{u.outletId ?? "Head office"}</td>
                <td>{u.active === false ? "Disabled" : u.mustChangePassword ? "Must change password" : "Active"}</td>
                <td>
                  {code?.userId === u.id
                    ? <span><span className="code">{code.code.slice(0, 4)} {code.code.slice(4)}</span> until {new Date(code.expiresAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}</span>
                    : canReset(u) && <button onClick={() => reset(u)}>Reset code</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
