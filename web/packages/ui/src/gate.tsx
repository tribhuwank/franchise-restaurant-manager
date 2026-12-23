"use client";
import { createContext, useContext, useEffect, useState, type FormEvent, type ReactNode } from "react";
import { call, Refused, session, type Session, type User } from "./api";
import { HOTEL_ROLES } from "./hotel-pages";
import { TwoStepScreen } from "./two-step";

/** Which site this sign-in is for: head office, the restaurant's outlet site or the hotel's desk. Each has its own address and sign-in page. */
export type Audience = "hq" | "outlet" | "hotel";
const ROLES: Record<Audience, string[]> = { hq: ["Owner", "HeadOffice"], outlet: ["Manager", "Cashier", "Cook", "TableManager", "Rider", "FrontDesk"], hotel: HOTEL_ROLES };
const WRONG_SITE: Record<Audience, string> = {
  hq: "Outlet teams have their own site: sign in at /outlet.",
  outlet: "This site is for outlet teams. Head office signs in on the head office site.",
  hotel: "This is the hotel's sign-in, for the front desk and the manager. The restaurant's team signs in at /outlet.",
};

type Account = { user: User; signOut: () => void; changePassword: () => void; twoStep: () => void; note: string | null };
const AccountContext = createContext<Account | null>(null);
/** The signed-in user, for the page shell. */
export const useAccount = () => useContext(AccountContext);
type Mode = "signin" | "reset" | "change" | "two-step";

/** Shows the sign-in form until someone allowed on this site signs in, and makes them replace a password someone else set. */
export function Gate({ children, audience = "hq" }: { children: ReactNode; audience?: Audience }) {
  const [user, setUser] = useState<User | null | undefined>(undefined);
  const [mode, setMode] = useState<Mode>("signin");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  // Set once the server has accepted the password and wants the code from the authenticator app.
  const [asked, setAsked] = useState(false);
  const [second, setSecond] = useState("");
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
    if (!ROLES[audience].includes(res.user.role)) {
      setError(WRONG_SITE[audience]);
      return;
    }
    session.set(res);
    setUser(res.user);
    setPassword(""); setNext(""); setAgain(""); setCode(""); setSecond(""); setAsked(false);
    setMode(res.user.mustChangePassword ? "change" : "signin");
  }

  async function run(e: FormEvent, action: () => Promise<void>) {
    e.preventDefault();
    setError(null);
    try { await action(); } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
  }
  const post = (path: string, body: unknown) => call<Session>(path, { method: "POST", body: JSON.stringify(body) });
  /** Sign-in and reset both stop at the second step for people who switched it on. */
  const orAsk = (then: (() => void) | null, action: () => Promise<Session>) => action().then(adopt).catch(e => {
    if (!(e instanceof Refused) || e.need !== "two-step-code") throw e;
    then?.();
    if (asked) { setSecond(""); throw e; }
    setAsked(true);
  });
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
      <form className="login" onSubmit={e => run(e, async () => {
        same();
        // The new password is set by then, so what's left is an ordinary sign-in with it.
        await orAsk(() => { setPassword(next); setNext(""); setAgain(""); setCode(""); setMode("signin"); }, () => post("/api/auth/reset", { username, code, newPassword: next }));
      })}>
        <h1>Reset password</h1>
        <p className="sub">{audience !== "hq" ? "Ask your manager for a reset code. Managers ask head office." : "Ask the owner or another head office user for a reset code."} It works once, for 30 minutes.</p>
        <label>Username<input autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} required /></label>
        <label>Reset code<input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={e => setCode(e.target.value)} required /></label>
        {newFields}
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Set new password</button>
        <button type="button" className="linkish" onClick={() => { setMode("signin"); setError(null); }}>Back to sign in</button>
      </form>
    );
  }
  if (!user && asked) {
    return (
      <form className="login" onSubmit={e => run(e, () => orAsk(null, () => post("/api/auth/login", { username, password, code: second })))}>
        <h1>One more step</h1>
        <p className="sub">Type the 6 digits your authenticator app shows for {username}. No phone? Use one of your recovery codes.</p>
        <label>Code<input key="second" autoFocus autoComplete="one-time-code" autoCapitalize="characters" value={second} onChange={e => setSecond(e.target.value)} maxLength={20} required /></label>
        {error && <p className="err">{error}</p>}
        <button className="pri" type="submit">Sign in</button>
        <button type="button" className="linkish" onClick={() => { setAsked(false); setSecond(""); setPassword(""); setError(null); }}>Back to sign in</button>
      </form>
    );
  }
  if (!user) {
    return (
      <form className="login" onSubmit={e => run(e, () => orAsk(null, () => post("/api/auth/login", { username, password })))}>
        {audience === "outlet" ? <>
          <h1>Outlet sign in</h1>
          <p className="sub">Managers, cashiers, table managers, cooks, riders and the front desk: everyone lands on their own dashboard.</p>
        </> : audience === "hotel" ? <>
          <h1>Hotel sign in</h1>
          <p className="sub">For the front desk and the manager: rooms, trips, events, services and guests.</p>
        </> : <h1>Sign in</h1>}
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
  if (mode === "two-step") return <TwoStepScreen user={user} onSession={res => { session.set(res); setUser(res.user); }} onClose={() => setMode("signin")} />;
  return (
    <AccountContext.Provider value={{ user, note, signOut: () => { session.clear(); setUser(null); }, changePassword: () => { setNote(null); setMode("change"); }, twoStep: () => { setNote(null); setMode("two-step"); } }}>
      {children}
    </AccountContext.Provider>
  );
}
