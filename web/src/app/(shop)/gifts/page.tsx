"use client";
import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { customerToken, methodLabel, rupees, shop, type Account, type ShopOutlet, type ShopOutletSummary, type ShopWallet } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

const AMOUNTS = [500, 1000, 2000, 5000];
const MAX: Record<string, number> = { NP: 25000, IN: 10000 };

/** Buy a Nepali Grains gift card: for yourself, or as a present with the code texted to them. */
export default function BuyGiftCard() {
  const { t } = useShopT();
  const router = useRouter();
  const [outlets, setOutlets] = useState<ShopOutletSummary[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [outlet, setOutlet] = useState<ShopOutlet | null>(null);
  const [account, setAccount] = useState<Account | null>(null);
  const [wallet, setWallet] = useState<ShopWallet | null>(null);
  const [amount, setAmount] = useState("1000");
  const [form, setForm] = useState({ buyerName: "", buyerPhone: "", recipientName: "", recipientPhone: "", message: "" });
  const [gift, setGift] = useState(true);
  const [pay, setPay] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    // A signed-in member starts with an outlet in their own country, so their wallet can pay.
    const me = customerToken.get() ? shop<Account>("/account").catch(() => null) : Promise.resolve(null);
    Promise.all([shop<ShopOutletSummary[]>("/outlets"), me]).then(([list, a]) => {
      setOutlets(list);
      setOutletId((list.find(o => o.countryCode === a?.countryCode) ?? list[0])?.id ?? null);
      if (!a) return;
      setAccount(a);
      setForm(f => ({ ...f, buyerName: a.name, buyerPhone: a.phone }));
      shop<ShopWallet>("/account/wallet").then(setWallet).catch(() => {});
    }).catch(e => setError(e.message));
  }, []);
  useEffect(() => {
    if (outletId === null) return;
    shop<ShopOutlet>(`/outlets/${outletId}`).then(o => { setOutlet(o); setPay(o.paymentMethods.find(m => m !== "Cash" && m !== "Card") ?? ""); }).catch(e => setError(e.message));
  }, [outletId]);

  const methods = outlet ? outlet.paymentMethods.filter(m => m !== "Cash" && m !== "Card") : [];
  const n = Number(amount) || 0;
  const canWallet = !!(outlet && account && wallet && account.countryCode === outlet.countryCode && wallet.balance >= n && n > 0);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setForm({ ...form, [k]: e.target.value });

  async function buy(e: FormEvent) {
    e.preventDefault();
    if (!outlet) return;
    setBusy(true); setError(null);
    try {
      const r = await shop<{ code: string }>("/gift-cards/buy", { method: "POST", body: {
        outletId: outlet.id, amount: n, paymentMethod: pay, buyerName: form.buyerName, buyerPhone: form.buyerPhone,
        ...(gift ? { recipientName: form.recipientName || undefined, recipientPhone: form.recipientPhone || undefined, message: form.message || undefined } : {}),
      } });
      router.push(`/gifts/bought/${r.code}`);
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); setBusy(false); }
  }

  return (
    <>
      <h1>{t("Nepali Grains gift cards")}</h1>
      <p className="muted">{t("Spend it on food at any Nepali Grains in the same country. Send it to someone with a note, or keep it for yourself.")}</p>
      <form onSubmit={buy}>
        <div className="gift-card wallet-card">
          <span>{t("Gift card")}</span>
          <b>{outlet ? rupees(n, outlet.currency) : "…"}</b>
          <small>{gift && form.recipientName ? t("For {name}", { name: form.recipientName }) : "Nepali Grains"}{gift && form.message ? ` · “${form.message}”` : ""}</small>
        </div>

        <h2>{t("Where it's for")}</h2>
        <label className="field">{t("Buy from")}
          <select value={outletId ?? ""} onChange={e => setOutletId(Number(e.target.value))}>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name}, {o.city} ({o.countryCode === "NP" ? "Nepal" : "India"})</option>)}
          </select></label>
        {outlet && <p className="muted">{outlet.countryCode === "NP" ? t("Works at every Nepali Grains in Nepal.") : t("Works at every Nepali Grains in India.")}</p>}

        <h2>{t("Amount")}</h2>
        <div className="chips">
          {AMOUNTS.map(a => <button key={a} type="button" className={`chip ${amount === String(a) ? "on" : ""}`} onClick={() => setAmount(String(a))}>{outlet ? rupees(a, outlet.currency) : a}</button>)}
        </div>
        <label className="field">{t("Or another amount")}
          <input inputMode="numeric" value={amount} onChange={e => setAmount(e.target.value.replace(/\D/g, ""))} /></label>
        {outlet && <p className="muted" style={{ fontSize: 13 }}>From 100 up to {rupees(MAX[outlet.countryCode], outlet.currency)}.</p>}

        <h2>{t("From you")}</h2>
        <label className="field">{t("Your name")}<input value={form.buyerName} onChange={set("buyerName")} autoComplete="name" /></label>
        <label className="field">{t("Your mobile number (we text you the code)")}<input inputMode="tel" value={form.buyerPhone} onChange={set("buyerPhone")} autoComplete="tel" /></label>

        <div className="chips">
          <button type="button" className={`chip ${gift ? "on" : ""}`} onClick={() => setGift(true)}>{t("🎁 It's a gift")}</button>
          <button type="button" className={`chip ${!gift ? "on" : ""}`} onClick={() => setGift(false)}>{t("For me")}</button>
        </div>
        {gift && <>
          <label className="field">{t("Their name")}<input value={form.recipientName} onChange={set("recipientName")} /></label>
          <label className="field">{t("Their mobile number (optional: we text them the code)")}<input inputMode="tel" value={form.recipientPhone} onChange={set("recipientPhone")} /></label>
          <label className="field">{t("Message (optional)")}<textarea value={form.message} onChange={set("message")} maxLength={200} rows={2} /></label>
        </>}

        <h2>{t("Payment")}</h2>
        {methods.map(m => (
          <label key={m} className={`radio ${pay === m ? "on" : ""}`}>
            <input type="radio" name="pay" checked={pay === m} onChange={() => setPay(m)} style={{ width: "auto", minHeight: 0 }} />
            <span>{t(methodLabel(m, false))}</span>
          </label>
        ))}
        {account && wallet && wallet.balance > 0 && outlet?.countryCode === account.countryCode && (
          <label className={`radio ${pay === "Wallet" ? "on" : ""}`}>
            <input type="radio" name="pay" checked={pay === "Wallet"} disabled={!canWallet} onChange={() => setPay("Wallet")} style={{ width: "auto", minHeight: 0 }} />
            <span>{t("Nepali Grains wallet")} · {t("{amount} left", { amount: rupees(wallet.balance, wallet.currency) })}{!canWallet ? ` (${t("not enough")})` : ""}</span>
          </label>
        )}
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" disabled={busy || !outlet || !pay || n < 100}>
          <span>{busy ? t("Starting…") : pay === "Wallet" ? t("Pay from wallet") : t("Pay with {method}", { method: t(methodLabel(pay, false)) })}</span><span>{outlet ? rupees(n, outlet.currency) : ""}</span>
        </button>
        <p className="muted" style={{ fontSize: 13 }}>{t("Gift cards can't be exchanged for cash.")}</p>
      </form>
    </>
  );
}
