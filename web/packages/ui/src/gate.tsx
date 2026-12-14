"use client";
import { createContext, useContext, useEffect, useState, type FormEvent, type ReactNode } from "react";
import { call, session, type Session, type User } from "./api";

const HEAD_OFFICE = ["Owner", "HeadOffice"];
/** Outlet managers may sign in too, and only see their own outlet's dashboard. */
const WEB_ROLES = [...HEAD_OFFICE, "Manager"];

type Account = { user: User; signOut: () => void; changePassword: () => void; note: string | null };
const AccountContext = createContext<Account | null>(null);
/** The signed-in head office user, for the page shell. */
export const useAccount = () => useContext(AccountContext);
type Mode = "signin" | "reset" | "change";

/** Shows the sign-in form until a head office user or outlet manager signs in, and makes them replace a password someone else set. */
export function Gate({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null | undefined>(undefined);
  const [mode, setMode] = useState<Mode>("signin");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [next, setNext] = useState("");
  const [again, setAgain] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);

  useEffect(() => {
    // Read the saved session after mount: sessionStorage doesn't exist during the server render.
    const check = () => setUser(session.get()?.user ?? null);
    check();
    const t = setInterval(check, 5_000);
    return () => clearInterval(t);
  }, []);

  function adopt(res: Session) {
    if (!WEB_ROLES.includes(res.user.role)) { setError("This site is for head office and outlet managers. Outlet staff use the mobile app."); return; }
    session.set(res);
    setUser(res.user);
    setPassword(""); setNext(""); setAgain(""); setCode("");
    setMode(res.user.mustChangePassword ? "change" : "signin");
  }

  async function run(e: FormEvent, action: () => Promise<void>) {
    e.preventDefault();
    setError(null);
    try { await action(); } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
  }
  const post = (path: string, body: unknown) => call<Session>(path, { method: "POST", body: JSON.stringify(body) });
  const same = () => { if (next !== again) throw new Error("The new passwords don't match."); };

  const newFields = (
    <>
      <label>New password<input type="password" autoComplete="new-password" minLength={8} value={next} onChange={e => setNext(e.target.value)} required /></label>
      <label>New password again<input type="password" autoComplete="new-password" value={again} onChange={e => setAgain(e.target.value)} required /></label>
    </>
  );

  if (user === undefined) return null;
  if (!user && mode === "reset") {
    return (
      <form className="login" onSubmit={e => run(e, async () => { same(); adopt(await post("/api/auth/reset", { username, code, newPassword: next })); })}>
        <h1>Reset password</h1>
        <p className="sub">Ask the owner or another head office user for a reset code. It works once, for 30 minutes.</p>
        <label>Username<input autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} required /></label>
        <label>Reset code<input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={e => setCode(e.target.value)} required /></label>
        {newFields}
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Set new password</button>
        <button type="button" className="linkish" onClick={() => { setMode("signin"); setError(null); }}>Back to sign in</button>
      </form>
    );
  }
  if (!user) {
    return (
      <form className="login" onSubmit={e => run(e, async () => adopt(await post("/api/auth/login", { username, password })))}>
        <h1>Sign in</h1>
        <label>Username<input id="username" autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} required /></label>
        <label>Password<input id="password" type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required /></label>
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Sign in</button>
        <button type="button" className="linkish" onClick={() => { setMode("reset"); setError(null); }}>Forgot password?</button>
      </form>
    );
  }
  if (user.mustChangePassword || mode === "change") {
    return (
      <form className="login" onSubmit={e => run(e, async () => {
        same();
        adopt(await post("/api/auth/password", { currentPassword: password, newPassword: next }));
        setNote("Password changed. Other devices signed in as you have been signed out.");
      })}>
        <h1>{user.mustChangePassword ? "Choose your own password" : "Change password"}</h1>
        {user.mustChangePassword && <p className="sub">Your password was set by someone else, so pick a new one only you know.</p>}
        <label>Current password<input type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required /></label>
        {newFields}
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Save new password</button>
        {user.mustChangePassword
          ? <button type="button" className="linkish" onClick={() => { session.clear(); setUser(null); }}>Sign out</button>
          : <button type="button" className="linkish" onClick={() => setMode("signin")}>Cancel</button>}
      </form>
    );
  }
  return (
    <AccountContext.Provider value={{ user, note, signOut: () => { session.clear(); setUser(null); }, changePassword: () => { setNote(null); setMode("change"); } }}>
      {children}
    </AccountContext.Provider>
  );
}
