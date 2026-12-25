"use client";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { shop, type Account, type PhoneCode } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/**
 * Lets the browser hand over the code when the text arrives, where it can (Chrome on Android, over https). It hands over only our own
 * text, for this site, after the customer agrees. Everywhere else the code is typed. Returns a way to stop waiting.
 */
function listenForCode(onCode: (code: string) => void): () => void {
  if (!("OTPCredential" in window)) return () => {};
  const stop = new AbortController();
  navigator.credentials.get({ otp: { transport: ["sms"] }, signal: stop.signal } as CredentialRequestOptions)
    .then(c => { const code = (c as { code?: string } | null)?.code; if (code && !stop.signal.aborted) onCode(code); }, () => {}); // refused or stopped: they type it
  return () => stop.abort();
}

/** One texted code: asking for it, filling it in when it arrives, and forgetting it. */
export function useTextedCode() {
  const [sent, setSent] = useState<PhoneCode | null>(null);
  const [code, setCode] = useState("");
  const stop = useRef<(() => void) | null>(null);
  const stopListening = () => { stop.current?.(); stop.current = null; };
  useEffect(() => stopListening, []);
  return {
    sent, code, setCode, stopListening,
    /** False when no text can be sent. onArrived runs if the browser reads the code from the text. */
    async ask(countryCode: string, phone: string, onArrived: (code: string) => void) {
      stopListening();
      setCode("");
      // Listening starts first, because the text can arrive before the server's answer.
      stop.current = listenForCode(c => { setCode(c); onArrived(c); });
      try {
        const c = await shop<PhoneCode>("/account/code", { method: "POST", body: { countryCode, phone } });
        setSent(c.needed ? c : null);
        if (!c.needed) stopListening();
        return c.needed;
      } catch (e) { stopListening(); throw e; }
    },
    reset() { stopListening(); setSent(null); setCode(""); },
  };
}

/** Where the texted code goes, and a button for a new one after the wait the server asks for. */
export function CodeField({ phone, sent, code, onCode, onResend }: { phone: string; sent: PhoneCode; code: string; onCode: (c: string) => void; onResend: () => void }) {
  const { t } = useShopT();
  return (
    <div role="group">
      <p className="muted" role="status">{t("We texted a code to {phone}. It works for {n} minutes.", { phone, n: sent.validMinutes })}</p>
      <label className="field">{t("Code from the text")}
        <input value={code} onChange={e => onCode(e.target.value.replace(/\D/g, "").slice(0, 6))} inputMode="numeric" autoComplete="one-time-code" autoFocus /></label>
      <Resend key={sent.resendSeconds + phone} sent={sent} onResend={onResend} />
    </div>
  );
}

function Resend({ sent, onResend }: { sent: PhoneCode; onResend: () => void }) {
  const { t } = useShopT();
  const [ready, setReady] = useState(false);
  useEffect(() => {
    const wait = setTimeout(() => setReady(true), sent.resendSeconds * 1000);
    return () => clearTimeout(wait);
  }, [sent]);
  if (!ready) return <p className="muted">{t("No text yet? You can ask again in a minute.")}</p>;
  return <button type="button" className="chip" onClick={() => { setReady(false); onResend(); }}>{t("Text me a new code")}</button>;
}

/** For an account whose number was never checked: until it is, the wallet on that number stays closed. */
export function ConfirmNumber({ me, onDone }: { me: Account; onDone: (a: Account) => void }) {
  const { t } = useShopT();
  const { sent, code, setCode, ask: text, stopListening } = useTextedCode();
  const [off, setOff] = useState(false);
  const [error, setError] = useState<string | null>(null);
  async function run(action: () => Promise<void>) {
    setError(null);
    try { await action(); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }
  const confirm = (c: string) => run(async () => { stopListening(); onDone(await shop<Account>("/account/verify", { method: "POST", body: { code: c } })); });
  const ask = () => run(async () => setOff(!await text(me.countryCode, me.phone, confirm)));
  return (
    <form onSubmit={(e: FormEvent) => { e.preventDefault(); confirm(code); }} className="card">
      <b>{t("Confirm your mobile number")}</b>
      <p className="muted">{t("We text you a code, so nobody else can use your wallet. Everything else already works.")}</p>
      {sent && <CodeField phone={me.phone} sent={sent} code={code} onCode={setCode} onResend={ask} />}
      {off && <p className="muted" role="status">{t("We can't send texts right now. Please try again later.")}</p>}
      {error && <p className="err" role="alert">{error}</p>}
      {sent ? <button className="chip on" disabled={code.length !== 6}>{t("Confirm")}</button>
        : <button type="button" className="chip on" onClick={ask}>{t("Text me a code")}</button>}
    </form>
  );
}
