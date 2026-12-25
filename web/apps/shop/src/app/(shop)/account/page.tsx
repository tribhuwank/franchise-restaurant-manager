"use client";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { InstallCard } from "../app-parts";
import { CodeField, ConfirmNumber } from "./phone-code";
import { customerToken, remembered, rupees, shop, type Account, type PastOrder, type PhoneCode, type ShopWallet } from "@/lib/shop";
import { dateLocale, useShopT } from "@/lib/shop-i18n";

type Mode = "signin" | "register";
const WALLET: Record<string, string> = { TopUp: "Top-up", Spent: "Paid", Refund: "Refund", Cashback: "Cashback", Adjustment: "Adjustment" };
const STATUS: Record<string, string> = { AwaitingPayment: "Waiting for payment", New: "Received", Preparing: "Cooking", Ready: "Ready", Served: "Done", Cancelled: "Cancelled" };

/** Sign in or sign up, then saved addresses and past orders with reorder. */
export default function AccountPage() {
  const { t, lang } = useShopT();
  const router = useRouter();
  const [me, setMe] = useState<Account | null | undefined>(undefined);
  const [orders, setOrders] = useState<PastOrder[]>([]);
  const [wallet, setWallet] = useState<ShopWallet | null>(null);
  const [mode, setMode] = useState<Mode>("signin");
  const [form, setForm] = useState({ countryCode: "NP", phone: "", name: "", password: "" });
  // The code texted at sign-up, once it's on its way.
  const [sent, setSent] = useState<PhoneCode | null>(null);
  const [code, setCode] = useState("");
  const [addr, setAddr] = useState({ label: "Home", address: "", note: "" });
  const [leaving, setLeaving] = useState<string | null>(null);
  const [claim, setClaim] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);

  const load = useCallback(() => {
    if (!customerToken.get()) { Promise.resolve().then(() => setMe(null)); return; }
    shop<Account>("/account").then(a => { setMe(a); return shop<PastOrder[]>("/account/orders"); }).then(setOrders).catch(() => setMe(null));
    shop<ShopWallet>("/account/wallet").then(setWallet).catch(() => setWallet(null));
  }, []);
  useEffect(load, [load]);

  async function run(e: FormEvent | null, action: () => Promise<void>) {
    e?.preventDefault();
    setError(null); setNote(null);
    try { await action(); } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
  }
  const textCode = async () => {
    const c = await shop<PhoneCode>("/account/code", { method: "POST", body: { countryCode: form.countryCode, phone: form.phone } });
    setCode(""); setSent(c.needed ? c : null);
    return c.needed;
  };
  const switchTo = (m: Mode) => { setMode(m); setSent(null); setError(null); };
  const signIn = (e: FormEvent) => run(e, async () => {
    if (mode === "register" && !sent && await textCode()) return; // now the code is asked for
    const r = await shop<{ token: string; account: Account }>(`/account/${mode === "signin" ? "login" : "register"}`, { method: "POST", body: sent ? { ...form, code } : form });
    setSent(null);
    customerToken.set(r.token);
    remembered.set("contact", { ...remembered.get("contact", { name: "", phone: "", address: "", note: "" }), name: r.account.name, phone: r.account.phone });
    setForm({ ...form, password: "" });
    load();
  });
  const signOut = () => run(null, async () => { await shop("/account/logout", { method: "POST" }); customerToken.set(null); setMe(null); setOrders([]); });
  const addAddress = (e: FormEvent) => run(e, async () => { setMe(await shop<Account>("/account/addresses", { method: "POST", body: addr })); setAddr({ label: "Home", address: "", note: "" }); });
  const removeAddress = (id: number) => run(null, async () => setMe(await shop<Account>(`/account/addresses/${id}`, { method: "DELETE" })));
  const claimOrder = (e: FormEvent) => run(e, async () => { await shop("/account/claim", { method: "POST", body: { code: claim } }); setClaim(""); setNote("Added to your orders."); load(); });
  const deleteAccount = (e: FormEvent) => run(e, async () => {
    await shop("/account/delete", { method: "POST", body: { password: leaving } });
    customerToken.set(null); setLeaving(null); setMe(null); setOrders([]); setWallet(null);
  });
  function reorder(o: PastOrder) {
    remembered.set(`basket.${o.outletId}`, Object.fromEntries(o.lines.map(l => [l.menuItemId, l.quantity])));
    router.push(`/order/${o.outletId}`);
  }

  if (me === undefined) return <p className="muted">{t("Loading…")}</p>;

  if (!me) return (
    <>
      <h1>{mode === "signin" ? t("Sign in") : t("Create an account")}</h1>
      <p className="muted">{t("Keep your addresses, see past orders and order again in two taps.")}</p>
      <div className="tabs">
        <button className={`chip ${mode === "signin" ? "on" : ""}`} onClick={() => switchTo("signin")}>{t("Sign in")}</button>
        <button className={`chip ${mode === "register" ? "on" : ""}`} onClick={() => switchTo("register")}>{t("New here")}</button>
      </div>
      <form onSubmit={signIn} className="card">
        <div className="chips">
          {[["NP", t("Nepal")], ["IN", t("India")]].map(([c, n]) => (
            <button type="button" key={c} className={`chip ${form.countryCode === c ? "on" : ""}`} onClick={() => { setForm({ ...form, countryCode: c }); setSent(null); }}>{n}</button>
          ))}
        </div>
        <label className="field">{t("Mobile number")}<input value={form.phone} onChange={e => { setForm({ ...form, phone: e.target.value }); setSent(null); }} inputMode="tel" autoComplete="tel" required /></label>
        {mode === "register" && <label className="field">{t("Name")}<input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} autoComplete="name" required minLength={2} maxLength={80} /></label>}
        <label className="field">{t("Password")}<input type="password" value={form.password} onChange={e => setForm({ ...form, password: e.target.value })}
          autoComplete={mode === "signin" ? "current-password" : "new-password"} placeholder={mode === "register" ? "8 or more characters" : ""} required minLength={mode === "register" ? 8 : undefined} /></label>
        {mode === "register" && <p className="muted">{t("We use your name and number for your orders and account. You must be 18 or older.")} <Link href="/privacy">{t("Privacy")}</Link> · <Link href="/terms">{t("Terms")}</Link></p>}
        {sent && <CodeField phone={form.phone} sent={sent} code={code} onCode={setCode} onResend={() => run(null, async () => { await textCode(); })} />}
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" style={{ width: "100%" }} disabled={sent !== null && code.length !== 6}><span>{mode === "signin" ? t("Sign in") : t("Create account")}</span><span>→</span></button>
      </form>
      <p className="muted">{t("Forgot your password? Call your Nepali Grains restaurant and order as a guest for now.")}</p>
      <InstallCard always />
    </>
  );

  return (
    <>
      <h1>{t("Namaste, {name}", { name: me.name.split(" ")[0] })}</h1>
      <p className="muted">{me.phone} · <button className="chip" onClick={signOut}>{t("Sign out")}</button></p>
      {error && <p className="err" role="alert">{error}</p>}
      {note && <p className="muted" role="status">{note}</p>}

      {!me.phoneVerified && <ConfirmNumber me={me} onDone={a => { setMe(a); load(); }} />}

      {wallet && <>
        <div className="gift-card wallet-card">
          <span>{t("Nepali Grains wallet")}</span>
          <b>{rupees(wallet.balance, wallet.currency)}</b>
          <small>{wallet.currency === "NPR" ? t("Top up at any of our restaurants in cash or by eSewa, Khalti or Fonepay. Pay with it when you order here, at the table or at the till.") : t("Top up at any of our restaurants in cash or by UPI. Pay with it when you order here, at the table or at the till.")}</small>
        </div>
        {wallet.entries.length > 0 && <div className="card rows" style={{ marginTop: 12 }}>
          {wallet.entries.slice(0, 10).map((e, i) => (
            <div key={i} className="row">
              <span>{t(WALLET[e.kind] ?? e.kind)}{e.orderNumber ? ` · ${t("bill #{n}", { n: e.orderNumber })}` : ""}{e.outlet ? ` · ${e.outlet}` : ""}
                <span className="muted"> · {new Date(e.at).toLocaleDateString(dateLocale(lang), { day: "numeric", month: "short" })}</span></span>
              <span style={{ whiteSpace: "nowrap" }}>{e.amount > 0 ? "+" : "−"}{rupees(Math.abs(e.amount), wallet.currency)}</span>
            </div>
          ))}
        </div>}
        <p className="muted" style={{ fontSize: 13 }}>{t("Wallet money can only be spent at Nepali Grains. It can't be cashed out or sent to someone else.")}</p>
      </>}

      <h2>{t("Your orders")}</h2>
      {orders.length === 0 && <p className="muted">{t("No orders yet.")} <Link href="/order">{t("Order now")}</Link></p>}
      <div className="items">
        {orders.map(o => (
          <div key={o.code} className="card rows">
            <div className="row"><b>{o.outletName} · #{o.number}</b><span>{rupees(o.total, o.currency)}</span></div>
            <span className="muted">{new Date(o.createdAt).toLocaleDateString(dateLocale(lang), { day: "numeric", month: "short" })} · {t(o.type)} · {o.delivered ? t("Delivered") : t(STATUS[o.status] ?? o.status)}{o.food ? ` · ${"★".repeat(o.food)}` : ""}</span>
            <span>{o.lines.map(l => `${l.quantity} × ${l.name}`).join(", ")}</span>
            <div className="chips">
              <button className="chip on" onClick={() => reorder(o)}>{t("Order again")}</button>
              <Link className="chip" href={`/track/${o.code}`}>{o.status === "Served" || o.delivered || o.status === "Cancelled" ? t("Details") : t("Track")}</Link>
            </div>
          </div>
        ))}
      </div>
      <form onSubmit={claimOrder} className="card" style={{ marginTop: 12 }}>
        <label className="field">{t("Ordered before signing up? Paste its tracking link")}
          <input value={claim} onChange={e => setClaim(e.target.value)} placeholder={t("…/track/abcd2345ef")} /></label>
        <button className="chip" disabled={!claim.trim()}>{t("Add to my orders")}</button>
      </form>

      <h2>{t("Saved addresses")}</h2>
      <div className="items">
        {me.addresses.map(a => (
          <div key={a.id} className="card item">
            <span><b>{a.label}</b><span className="muted">{a.address}{a.note ? ` · ${a.note}` : ""}</span></span>
            <button className="chip" style={{ flexShrink: 0 }} onClick={() => removeAddress(a.id)} aria-label={t("Remove {label}", { label: a.label })}>{t("Remove")}</button>
          </div>
        ))}
      </div>
      <form onSubmit={addAddress} className="card" style={{ marginTop: 12 }}>
        <div className="chips">
          {["Home", "Work", "Other"].map(l => <button type="button" key={l} className={`chip ${addr.label === l ? "on" : ""}`} onClick={() => setAddr({ ...addr, label: l })}>{t(l)}</button>)}
        </div>
        <label className="field">{t("Address")}<textarea value={addr.address} onChange={e => setAddr({ ...addr, address: e.target.value })} maxLength={200} /></label>
        <label className="field">{t("Directions for the rider")}<input value={addr.note} onChange={e => setAddr({ ...addr, note: e.target.value })} maxLength={200} /></label>
        <button className="chip on" disabled={addr.address.trim().length < 5}>{t("Save address")}</button>
      </form>
      <InstallCard always />

      <h2 id="delete">{t("Delete my account")}</h2>
      <p className="muted">{t("This removes your account, saved addresses, and your name, number and address from its orders. Bills we must keep for tax stay. It can't be undone.")}</p>
      {leaving === null ? <button className="chip" onClick={() => setLeaving("")}>{t("Delete my account")}</button> : (
        <form onSubmit={deleteAccount} className="card">
          <label className="field">{t("Your password, to confirm")}<input type="password" value={leaving} onChange={e => setLeaving(e.target.value)} autoComplete="current-password" /></label>
          {error && <p className="err" role="alert">{error}</p>}
          <div className="chips">
            <button className="chip on" disabled={!leaving}>{t("Delete for good")}</button>
            <button type="button" className="chip" onClick={() => setLeaving(null)}>{t("Keep my account")}</button>
          </div>
        </form>
      )}
    </>
  );
}
