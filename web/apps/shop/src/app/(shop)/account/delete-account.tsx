"use client";
import { useState, type FormEvent } from "react";
import { CodeField, useTextedCode } from "./phone-code";
import { shop, type Account } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** Confirmed with a new code, or with the password on an account that has one. */
export function DeleteAccount({ me, onDone }: { me: Account; onDone: () => void }) {
  const { t } = useShopT();
  const { sent, code, setCode, ask: text, reset, stopListening } = useTextedCode();
  const [open, setOpen] = useState(false);
  const [password, setPassword] = useState("");
  const [off, setOff] = useState(false);
  const [error, setError] = useState<string | null>(null);
  async function run(action: () => Promise<void>) {
    setError(null);
    try { await action(); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }
  // An arriving code is only filled in: deleting always takes a tap.
  const ask = () => run(async () => setOff(!await text(me.countryCode, me.phone, () => {})));
  const remove = (e: FormEvent) => {
    e.preventDefault();
    run(async () => { stopListening(); await shop("/account/delete", { method: "POST", body: sent ? { code } : { password } }); onDone(); });
  };
  const keep = () => { setOpen(false); setPassword(""); setOff(false); setError(null); reset(); };
  return (
    <>
      <h2 id="delete">{t("Delete my account")}</h2>
      <p className="muted">{t("This removes your account, saved addresses, and your name, number and address from its orders. Bills we must keep for tax stay. It can't be undone.")}</p>
      {!open ? <button className="chip" onClick={() => setOpen(true)}>{t("Delete my account")}</button> : (
        <form onSubmit={remove} className="card">
          {sent ? <CodeField phone={me.phone} sent={sent} code={code} onCode={setCode} onResend={ask} />
            : me.hasPassword ? <label className="field">{t("Your password, to confirm")}<input type="password" value={password} onChange={e => setPassword(e.target.value)} autoComplete="current-password" /></label>
            : <p className="muted">{t("We text you a code to make sure it's you.")}</p>}
          {off && <p className="muted" role="status">{t("We can't send texts right now. Please try again later.")}</p>}
          {error && <p className="err" role="alert">{error}</p>}
          <div className="chips" style={{ flexWrap: "wrap" }}>
            {(sent || me.hasPassword) && <button className="chip on" disabled={sent ? code.length !== 6 : !password}>{t("Delete for good")}</button>}
            {!sent && <button type="button" className="chip" onClick={ask}>{t("Text me a code")}</button>}
            <button type="button" className="chip" onClick={keep}>{t("Keep my account")}</button>
          </div>
        </form>
      )}
    </>
  );
}
