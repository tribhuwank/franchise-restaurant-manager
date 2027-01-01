"use client";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { InstallCard } from "../app-parts";
import { DeleteAccount } from "./delete-account";
import { ConfirmNumber } from "./phone-code";
import { SignIn } from "./sign-in";
import { has, useAbout } from "@/lib/about";
import { customerToken, remembered, rupees, shop, type Account, type CustomerSession, type PastOrder, type ShopWallet } from "@/lib/shop";
import { dateLocale, useShopT } from "@/lib/shop-i18n";

const WALLET: Record<string, string> = { TopUp: "Top-up", Spent: "Paid", Refund: "Refund", Cashback: "Cashback", Adjustment: "Adjustment" };
const STATUS: Record<string, string> = { AwaitingPayment: "Waiting for payment", New: "Received", Preparing: "Cooking", Ready: "Ready", Served: "Done", Cancelled: "Cancelled" };

/** Sign in or sign up, then saved addresses and past orders with reorder. */
export default function AccountPage() {
  const { t, lang } = useShopT();
  const router = useRouter();
  const [me, setMe] = useState<Account | null | undefined>(undefined);
  const [orders, setOrders] = useState<PastOrder[]>([]);
  const wallets = has(useAbout().off, "Regulars");
  const [wallet, setWallet] = useState<ShopWallet | null>(null);
  const [addr, setAddr] = useState({ label: "Home", address: "", note: "" });
  const [claim, setClaim] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);

  const load = useCallback(() => {
    if (!customerToken.get()) { Promise.resolve().then(() => setMe(null)); return; }
    shop<Account>("/account").then(a => { setMe(a); return shop<PastOrder[]>("/account/orders"); }).then(setOrders).catch(() => setMe(null));
  }, []);
  useEffect(load, [load]);
  // Once for each person, and again when they confirm their number, which opens the wallet. Not each time they save an address.
  const walletOf = me && wallets ? `${me.id} ${me.phoneVerified}` : null;
  useEffect(() => { if (walletOf) shop<ShopWallet>("/account/wallet").then(setWallet).catch(() => setWallet(null)); }, [walletOf]);

  async function run(e: FormEvent | null, action: () => Promise<void>) {
    e?.preventDefault();
    setError(null); setNote(null);
    try { await action(); } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
  }
  const signedIn = (s: CustomerSession) => {
    customerToken.set(s.token);
    remembered.set("contact", { ...remembered.get("contact", { name: "", phone: "", address: "", note: "" }), name: s.account.name, phone: s.account.phone });
    load();
  };
  const signOut = () => run(null, async () => { await shop("/account/logout", { method: "POST" }); customerToken.set(null); setMe(null); setOrders([]); setWallet(null); });
  const addAddress = (e: FormEvent) => run(e, async () => { setMe(await shop<Account>("/account/addresses", { method: "POST", body: addr })); setAddr({ label: "Home", address: "", note: "" }); });
  const removeAddress = (id: number) => run(null, async () => setMe(await shop<Account>(`/account/addresses/${id}`, { method: "DELETE" })));
  const claimOrder = (e: FormEvent) => run(e, async () => { await shop("/account/claim", { method: "POST", body: { code: claim } }); setClaim(""); setNote("Added to your orders."); load(); });
  const deleted = () => { customerToken.set(null); setMe(null); setOrders([]); setWallet(null); };
  function reorder(o: PastOrder) {
    remembered.set(`basket.${o.outletId}`, Object.fromEntries(o.lines.map(l => [l.menuItemId, l.quantity])));
    router.push(`/order/${o.outletId}`);
  }

  if (me === undefined) return <p className="muted">{t("Loading…")}</p>;

  if (!me) return <SignIn onDone={signedIn} />;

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

      <DeleteAccount me={me} onDone={deleted} />
    </>
  );
}
