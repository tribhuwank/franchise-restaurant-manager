"use client";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { call, session, type User } from "@/lib/api";

const HEAD_OFFICE = ["Owner", "HeadOffice"];

/** Shows the sign-in form until a head office user signs in. */
export function Gate({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null | undefined>(undefined);
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    // Read the saved session after mount: sessionStorage doesn't exist during the server render.
    const check = () => setUser(session.get()?.user ?? null);
    check();
    const t = setInterval(check, 5_000);
    return () => clearInterval(t);
  }, []);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      const res = await call<{ token: string; expiresAt: string; user: User }>("/api/auth/login", { method: "POST", body: JSON.stringify({ username, password }) });
      if (!HEAD_OFFICE.includes(res.user.role)) { setError("This site is for head office. Outlet staff use the mobile app."); return; }
      session.set(res);
      setUser(res.user);
      setPassword("");
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
  }

  if (user === undefined) return null;
  if (!user) {
    return (
      <form className="login" onSubmit={submit}>
        <h1>Sign in</h1>
        <label>Username<input id="username" autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} required /></label>
        <label>Password<input id="password" type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required /></label>
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Sign in</button>
      </form>
    );
  }
  return (
    <>
      <p className="who">{user.displayName} · <button onClick={() => { session.clear(); setUser(null); }}>Sign out</button></p>
      {children}
    </>
  );
}
