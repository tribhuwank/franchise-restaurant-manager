"use client";
import { useEffect, useState } from "react";
import QRCode from "qrcode";
import { call, session, SignedOut, type Session, type User } from "./api";

type State = { on: boolean; since: string | null; recoveryCodesLeft: number };
type Key = { key: string; uri: string };
type Done = Session & { recoveryCodes: string[] };

/** Switch the authenticator-app code at sign-in on or off. Works with any free app (Aegis, Google or Microsoft Authenticator). */
export function TwoStepScreen({ user, onSession, onClose }: { user: User; onSession: (s: Session) => void; onClose: () => void }) {
  const [state, setState] = useState<State | null>(null);
  const [key, setKey] = useState<(Key & { picture: string }) | null>(null);
  const [codes, setCodes] = useState<string[] | null>(null);
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setError(e instanceof Error ? e.message : String(e)); };
  useEffect(() => { call<State>("/api/auth/two-step").then(setState).catch(fail); }, []);

  const send = <T,>(path: string, body: unknown) => call<T>(`/api/auth/two-step/${path}`, { method: "POST", body: JSON.stringify(body) });
  const run = (work: () => Promise<void>) => (e: React.FormEvent) => {
    e.preventDefault(); setError(null); setBusy(true);
    work().catch(fail).finally(() => setBusy(false));
  };
  const start = run(async () => {
    const k = await send<Key>("start", { password });
    setKey({ ...k, picture: await QRCode.toDataURL(k.uri, { margin: 1, width: 220 }) });
    setPassword("");
  });
  const confirm = run(async () => {
    const { recoveryCodes, ...next } = await send<Done>("confirm", { code });
    onSession(next);
    setCode(""); setKey(null); setCodes(recoveryCodes);
  });
  const off = run(async () => {
    setState(await send<State>("off", { password, code }));
    setPassword(""); setCode("");
    const s = session.get();
    if (s) onSession({ ...s, user: { ...s.user, twoStep: false } });
  });
  const save = () => {
    const a = Object.assign(document.createElement("a"), { download: "recovery-codes.txt",
      href: URL.createObjectURL(new Blob([`Recovery codes for ${user.username}. Each works once.\n\n${codes!.join("\n")}\n`], { type: "text/plain" })) });
    a.click();
    URL.revokeObjectURL(a.href);
  };

  const err = error && <p className="err" role="alert">{error}</p>;
  const back = <button type="button" className="linkish" onClick={onClose}>Back</button>;
  if (codes) return (
    <div className="login">
      <h1>Two-step sign-in is on</h1>
      <p className="sub">Keep these recovery codes somewhere safe, away from your phone. Each one signs you in once if you lose it. They won&apos;t be shown again.</p>
      <pre className="two-step-codes">{codes.join("\n")}</pre>
      <button type="button" onClick={save}>Save as a file</button>
      <button type="button" className="pri" onClick={onClose}>I&apos;ve kept them</button>
    </div>
  );
  if (key) return (
    <form className="login" onSubmit={confirm}>
      <h1>Scan this with your app</h1>
      <p className="sub">Use a free authenticator app, such as Aegis, Google Authenticator or Microsoft Authenticator. Then type the 6 digits it shows.</p>
      {/* eslint-disable-next-line @next/next/no-img-element */}
      <img src={key.picture} alt="QR code for your authenticator app" width={220} height={220} style={{ justifySelf: "center", borderRadius: 12 }} />
      <p className="sub" style={{ margin: 0 }}>Can&apos;t scan it? Type this key: <code style={{ overflowWrap: "anywhere" }}>{key.key.match(/.{1,4}/g)!.join(" ")}</code></p>
      <label>Code from the app<input inputMode="numeric" autoComplete="one-time-code" maxLength={8} value={code} onChange={e => setCode(e.target.value)} required /></label>
      {err}
      <button className="pri" type="submit" disabled={busy}>Switch it on</button>
      {back}
    </form>
  );
  if (!state) return <div className="login"><h1>Two-step sign-in</h1>{err ?? <p className="sub">Loading…</p>}{back}</div>;
  return (
    <form className="login" onSubmit={state.on ? off : start}>
      <h1>Two-step sign-in</h1>
      <p className="sub">{state.on
        ? `It's on. You have ${state.recoveryCodesLeft} recovery code${state.recoveryCodesLeft === 1 ? "" : "s"} left. To switch it off, or to start again with a new phone, enter your password and a code.`
        : "Signing in will ask for your password and a code from your phone, so a stolen password isn't enough. Other devices signed in as you will be signed out."}</p>
      <label>Your password<input type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required /></label>
      {state.on && <label>Code from the app, or a recovery code<input autoComplete="one-time-code" maxLength={20} value={code} onChange={e => setCode(e.target.value)} required /></label>}
      {err}
      <button className="pri" type="submit" disabled={busy}>{state.on ? "Switch it off" : "Next"}</button>
      {back}
    </form>
  );
}
