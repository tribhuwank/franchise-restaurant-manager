"use client";
import Link from "next/link";
import { useState, type FormEvent } from "react";
import { InstallCard } from "../app-parts";
import { CodeField, useTextedCode } from "./phone-code";
import { shop, type CustomerSession, type SignInAnswer } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/**
 * number: ask for it. code: it's on its way. name: a new customer. older: an account that never proved this number, so its password is asked.
 * password: no text can be sent right now, so a password signs in or up instead.
 */
type Step = "number" | "code" | "name" | "older" | "password";

/** Mobile number, then the code texted to it. The same for new and returning customers. */
export function SignIn({ onDone }: { onDone: (s: CustomerSession) => void }) {
  const { t } = useShopT();
  const { sent, code, setCode, ask, reset, stopListening } = useTextedCode();
  const [step, setStep] = useState<Step>("number");
  const [isNew, setIsNew] = useState(false);
  const [form, setForm] = useState({ countryCode: "NP", phone: "", name: "", password: "" });
  const [startFresh, setStartFresh] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<void>) {
    setError(null); setBusy(true);
    try { await action(); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    setBusy(false);
  }
  /** Another number starts again. */
  const number = (change: { phone?: string; countryCode?: string }) => { setForm({ ...form, ...change, password: "" }); reset(); setStartFresh(false); setStep("number"); setError(null); };
  const textCode = () => run(async () => {
    const texted = await ask(form.countryCode, form.phone, c => enter(c));
    setStep(texted ? "code" : "password");
  });
  const enter = (c: string, extra: { name?: string; password?: string; startFresh?: boolean } = {}) => run(async () => {
    stopListening();
    const { need, session } = await shop<SignInAnswer>("/account/sign-in", { method: "POST", body: { countryCode: form.countryCode, phone: form.phone, code: c, ...extra } });
    if (session) onDone(session); else setStep(need === "password" ? "older" : "name");
  });
  const withPassword = () => run(async () => onDone(await shop<CustomerSession>(`/account/${isNew ? "register" : "login"}`, { method: "POST", body: form })));
  const fresh = () => { setStartFresh(true); enter(code, { startFresh: true }); };
  function submit(e: FormEvent) {
    e.preventDefault();
    if (step === "number") textCode();
    else if (step === "code") enter(code);
    else if (step === "name") enter(code, { name: form.name, startFresh });
    else if (step === "older") enter(code, { password: form.password });
    else withPassword();
  }

  const password = (
    <label className="field">{t("Password")}<input type="password" value={form.password} onChange={e => setForm({ ...form, password: e.target.value })}
      autoComplete={isNew && step === "password" ? "new-password" : "current-password"} placeholder={isNew && step === "password" ? t("8 or more characters") : ""} required minLength={isNew && step === "password" ? 8 : undefined} /></label>
  );
  const go = step === "number" ? t("Continue") : step === "name" || (step === "password" && isNew) ? t("Create account") : t("Sign in");
  return (
    <>
      <h1>{t("Sign in")}</h1>
      <p className="muted">{t("Keep your addresses, see past orders and order again in two taps.")}</p>
      <form onSubmit={submit} className="card">
        <div className="chips">
          {[["NP", t("Nepal")], ["IN", t("India")]].map(([c, n]) => (
            <button type="button" key={c} className={`chip ${form.countryCode === c ? "on" : ""}`} onClick={() => number({ countryCode: c })}>{n}</button>
          ))}
        </div>
        <label className="field">{t("Mobile number")}<input value={form.phone} onChange={e => number({ phone: e.target.value })} inputMode="tel" autoComplete="tel" required /></label>
        {step === "number" && <p className="muted">{t("We text a code to this number. If we can't, you use a password instead.")}</p>}
        {step === "number" && <p className="muted" style={{ fontSize: 13 }}>{t("We use your number to sign you in and to reach you about your orders. By going on you confirm you are 18 or older, or have a parent's permission.")} <Link href="/privacy">{t("Privacy")}</Link></p>}
        {step === "code" && sent && <CodeField phone={form.phone} sent={sent} code={code} onCode={setCode} onResend={textCode} />}
        {step === "name" && <>
          <p className="muted" role="status">{t("Your number is confirmed. What should we call you?")}</p>
          <label className="field">{t("Name")}<input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} autoComplete="name" autoFocus required minLength={2} maxLength={80} /></label>
        </>}
        {step === "older" && <>
          <p className="muted" role="status">{t("This number has an older account. Enter its password once to keep its addresses and orders. After that, a code is enough.")}</p>
          {password}
        </>}
        {step === "password" && <>
          <p className="muted" role="status">{t("We can't text a code to this number right now, so please use a password.")}</p>
          <div className="chips">
            <button type="button" className={`chip ${isNew ? "" : "on"}`} onClick={() => setIsNew(false)}>{t("I have an account")}</button>
            <button type="button" className={`chip ${isNew ? "on" : ""}`} onClick={() => setIsNew(true)}>{t("New here")}</button>
          </div>
          {isNew && <label className="field">{t("Name")}<input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} autoComplete="name" required minLength={2} maxLength={80} /></label>}
          {password}
        </>}
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" style={{ width: "100%" }} disabled={busy || (step === "code" && code.length !== 6)}><span>{go}</span><span>→</span></button>
        {step === "older" && <button type="button" className="chip" style={{ marginTop: 12 }} disabled={busy} onClick={fresh}>{t("I don't know it. Start a new account")}</button>}
        {error && (step === "name" || step === "older") && <button type="button" className="chip" style={{ marginTop: 12 }} disabled={busy} onClick={textCode}>{t("Text me a new code")}</button>}
      </form>
      <p className="muted">{t("Text not arriving? You can always order without an account.")}</p>
      <InstallCard always />
    </>
  );
}
