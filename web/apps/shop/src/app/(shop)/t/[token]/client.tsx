"use client";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useState } from "react";
import { methodLabel, rupees, shop, type ShopItem } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";
import { AllergyNote, DishFacts } from "../../dish-facts";
import { DishPhoto, PhotoNote } from "../../dish-photo";

type Line = { menuItemId: number; name: string; quantity: number; unitPrice: number };
type Payment = { method: string; status: string; checkoutUrl: string | null; qrImageUrl: string | null; error: string | null };
type QrTable = {
  outlet: string; city: string; table: string; currency: string; taxMode: string; taxRate: number; taxName: string;
  open: boolean; ordering: boolean; closed: string | null; menu: ShopItem[];
  rounds: { number: number; status: string; at: string; lines: Line[] }[];
  toPay: Line[]; subtotal: number; tax: number; total: number;
  bills: { number: number; status: string; total: number; payment: Payment | null }[];
  payMethods: string[]; call: string | null;
};

const STATUS: Record<string, string> = {
  New: "Sent to the kitchen", Preparing: "Being cooked", Ready: "Ready, coming to you", Completed: "Served", Cancelled: "Cancelled",
};

/** The page a table's QR code opens: seated guests order rounds, call staff and pay the bill from their phone. */
export default function TablePage() {
  const { t: tr } = useShopT();
  const { token } = useParams<{ token: string }>();
  const [t, setT] = useState<QrTable | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [basket, setBasket] = useState<Record<number, number>>({});
  const [cat, setCat] = useState<string | null>(null);
  const [view, setView] = useState<"menu" | "bill">("menu");
  const [busy, setBusy] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  // Paying from a Nepali Grains wallet: the guest's number, then the code texted to it.
  const [wallet, setWallet] = useState<{ phone: string; code: string; sent: string | null } | null>(null);

  const paying = t?.bills.some(b => b.status === "AwaitingPayment") ?? false;
  const load = useCallback(async () => {
    try { setT(await shop<QrTable>(`/table/${token}${paying ? "/check" : ""}`, paying ? { method: "POST" } : undefined)); setError(null); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }, [token, paying]);
  useEffect(() => {
    const first = setTimeout(load, 0);
    const id = setInterval(load, paying ? 5_000 : 15_000);
    return () => { clearTimeout(first); clearInterval(id); };
  }, [load, paying]);

  const cats = useMemo(() => [...new Set(t?.menu.map(m => m.category) ?? [])], [t]);
  const current = cat ?? cats[0] ?? null;
  if (!t) return error ? <><h1>{tr("Table not found")}</h1><p className="muted">{tr("This code doesn't work any more. Please ask our staff for help.")}</p></> : <p className="muted">{tr("Loading your table…")}</p>;

  const money = (n: number) => rupees(n, t.currency);
  const add = (id: number, d: number) => setBasket(b => { const n = Math.max(0, (b[id] ?? 0) + d); const next = { ...b, [id]: n }; if (!n) delete next[id]; return next; });
  const count = Object.values(basket).reduce((a, b) => a + b, 0);
  const basketTotal = Object.entries(basket).reduce((a, [id, q]) => a + (t.menu.find(m => m.id === +id)?.price ?? 0) * q, 0);
  const taxNote = t.taxMode === "Inclusive" ? tr("Prices include {rate}% {tax}", { rate: Math.round(t.taxRate * 100), tax: t.taxName }) : tr("{rate}% {tax} is added to the bill", { rate: Math.round(t.taxRate * 100), tax: t.taxName });

  async function act(label: string, path: string, body: unknown, done?: string) {
    setBusy(label); setError(null); setNote(null);
    try { setT(await shop<QrTable>(`/table/${token}${path}`, { method: "POST", body })); if (done) setNote(done); return true; }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); return false; }
    finally { setBusy(null); }
  }
  async function send() {
    const lines = Object.entries(basket).map(([id, quantity]) => ({ menuItemId: +id, quantity }));
    if (await act("send", "/order", { lines, clientOrderId: crypto.randomUUID() }, tr("Sent to the kitchen. We'll bring it to your table."))) { setBasket({}); setView("bill"); window.scrollTo(0, 0); }
  }

  const awaiting = t.bills.find(b => b.status === "AwaitingPayment");
  const paid = !t.open && t.bills.length > 0 && t.bills.every(b => b.status !== "AwaitingPayment");
  return (
    <>
      <h1>{t.table}</h1>
      <p className="muted">{t.outlet}, {t.city} · {taxNote}</p>
      {paid && <p className="card"><b>{tr("Thank you, your bill is paid.")}</b><br /><span className="muted">{tr("We hope to see you again soon.")}</span></p>}
      {t.closed && !paid && <p className="card err">{t.closed}</p>}
      {note && <p className="card" role="status">✅ {note}</p>}
      {error && <p className="err" role="alert">{error}</p>}

      {t.open && (
        <div className="chips">
          <button className="chip" disabled={busy !== null} onClick={() => act("waiter", "/call", { kind: "waiter" }, tr("Our staff are on their way."))}>{tr("Call staff")}</button>
          <button className="chip" disabled={busy !== null} onClick={() => act("bill", "/call", { kind: "bill" }, tr("We'll bring your bill."))}>{tr("🧾 Ask for the bill")}</button>
          {t.call && <span className="tag ok" style={{ alignSelf: "center" }}>{t.call === "bill" ? tr("Bill requested") : tr("Staff called")}</span>}
        </div>
      )}

      <div className="tabs" role="tablist">
        <button role="tab" aria-selected={view === "menu"} className={`chip ${view === "menu" ? "on" : ""}`} onClick={() => setView("menu")}>{tr("Menu")}</button>
        <button role="tab" aria-selected={view === "bill"} className={`chip ${view === "bill" ? "on" : ""}`} onClick={() => setView("bill")}>
          Your table{t.toPay.length > 0 ? ` · ${money(t.total)}` : ""}</button>
      </div>

      {view === "menu" ? <>
        <div className="chips" role="tablist">
          {cats.map(c => <button key={c} role="tab" aria-selected={c === current} className={`chip ${c === current ? "on" : ""}`} onClick={() => setCat(c)}>{c}</button>)}
        </div>
        <PhotoNote dishes={t.menu.filter(m => m.category === current)} />
        <AllergyNote />
        <div className="items">
          {t.menu.filter(m => m.category === current).map(m => (
            <div key={m.id} className="card item">
              <DishPhoto dish={m} />
              <span className="what"><b>{m.name}</b><span className="muted">{money(m.price)}</span><DishFacts dish={m} /></span>
              {!t.ordering ? null : basket[m.id] ? (
                <span className="qty">
                  <button aria-label={tr("One less {name}", { name: m.name })} onClick={() => add(m.id, -1)}>−</button>
                  <b aria-live="polite">{basket[m.id]}</b>
                  <button aria-label={tr("One more {name}", { name: m.name })} onClick={() => add(m.id, 1)}>+</button>
                </span>
              ) : <button className="add" onClick={() => add(m.id, 1)} aria-label={`Add ${m.name}`}>{tr("Add")}</button>}
            </div>
          ))}
        </div>
        {count > 0 && t.ordering && (
          <div className="cta"><div>
            <button className="go" disabled={busy !== null || paying} onClick={send}>
              <span>{busy === "send" ? tr("Sending…") : count === 1 ? tr("Send 1 item to the kitchen") : tr("Send {n} items to the kitchen", { n: count })}</span><span>{money(basketTotal)}</span>
            </button>
          </div></div>
        )}
      </> : <>
        {t.rounds.length === 0 && <p className="muted">{tr("Nothing ordered yet. Pick dishes from the menu and send them to the kitchen.")}</p>}
        {t.rounds.map(r => (
          <div key={r.number} className="card rows" style={{ marginBottom: 10 }}>
            <div className="row"><b>{tr("Order {n}", { n: r.number })}</b><span className="tag">{tr(STATUS[r.status] ?? r.status)}</span></div>
            {r.lines.map(l => <div key={l.menuItemId} className="row"><span>{l.quantity} × {l.name}</span><span>{money(l.unitPrice * l.quantity)}</span></div>)}
          </div>
        ))}
        {t.toPay.length > 0 && (
          <div className="card rows">
            <b>{tr("To pay")}</b>
            {t.taxMode === "Exclusive" && <>
              <div className="row"><span>{tr("Food")}</span><span>{money(t.subtotal)}</span></div>
              <div className="row"><span>{t.taxName} {Math.round(t.taxRate * 100)}%</span><span>{money(t.tax)}</span></div>
            </>}
            <div className="row total"><span>{tr("Total")}</span><span>{money(t.total)}</span></div>
            {t.taxMode === "Inclusive" && <span className="muted">{tr("Includes {tax} of {amount}", { tax: t.taxName, amount: money(t.tax) })}</span>}
            {!awaiting && t.payMethods.length > 0 && <>
              <span className="muted" style={{ marginTop: 8 }}>{tr("Pay from your phone, or pay our staff with cash or card.")}</span>
              {t.payMethods.filter(m => m !== "Wallet").map(m => (
                <button key={m} className="go" disabled={busy !== null} onClick={() => act("pay", "/pay", { method: m })}>
                  <span>{busy === "pay" ? tr("Starting…") : tr("Pay with {method}", { method: tr(methodLabel(m, false)) })}</span><span>{money(t.total)}</span>
                </button>
              ))}
              {t.payMethods.includes("Wallet") && !wallet && <button className="go" disabled={busy !== null} onClick={() => setWallet({ phone: "", code: "", sent: null })}>
                <span>{tr("Pay from my Nepali Grains wallet")}</span><span>{money(t.total)}</span>
              </button>}
              {wallet && <div className="card rows wallet-pay">
                <b>{tr("Nepali Grains wallet")}</b>
                <label className="field">{tr("Your mobile number")}
                  <input inputMode="tel" value={wallet.phone} onChange={e => setWallet({ ...wallet, phone: e.target.value, sent: null })} /></label>
                {!wallet.sent && <button className="chip on" disabled={busy !== null || wallet.phone.replace(/\D/g, "").length < 10} onClick={async () => {
                  setBusy("code"); setError(null);
                  try { const r = await shop<{ phone: string; validMinutes: number }>(`/table/${token}/wallet-code`, { method: "POST", body: { phone: wallet.phone } });
                    setWallet({ ...wallet, sent: tr("If {phone} has a wallet, we've texted it a code. It works for {n} minutes.", { phone: r.phone, n: r.validMinutes }) }); }
                  catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(null); }
                }}>{busy === "code" ? tr("Sending…") : tr("Text me a code")}</button>}
                {wallet.sent && <>
                  <span className="muted">{wallet.sent}</span>
                  <label className="field">{tr("Code")}
                    <input inputMode="numeric" maxLength={6} value={wallet.code} onChange={e => setWallet({ ...wallet, code: e.target.value })} /></label>
                  <button className="go" disabled={busy !== null || wallet.code.length !== 6}
                    onClick={async () => { if (await act("pay", "/pay", { method: "Wallet", phone: wallet.phone, code: wallet.code }, tr("Paid from your wallet. Thank you!"))) setWallet(null); }}>
                    <span>{busy === "pay" ? tr("Paying…") : tr("Pay from wallet")}</span><span>{money(t.total)}</span>
                  </button>
                </>}
                <button className="chip" onClick={() => setWallet(null)}>{tr("Cancel")}</button>
              </div>}
            </>}
          </div>
        )}
        {t.bills.map(b => b.payment && (
          <div key={b.number} className="card rows" style={{ marginTop: 10 }}>
            <div className="row"><b>{tr("Bill {n}", { n: b.number })} · {tr(b.payment.method)}</b><span className={`tag ${b.status === "AwaitingPayment" ? "" : "ok"}`}>{b.status === "AwaitingPayment" ? tr("Waiting for payment") : tr("Paid")}</span></div>
            {b.status === "AwaitingPayment" && <>
              {b.payment.qrImageUrl && <>
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img className="qr" src={b.payment.qrImageUrl} alt={tr("QR code to pay {amount}", { amount: money(b.total) })} />
                <span className="muted">{tr("Scan with your {app} app.", { app: b.payment.method })}</span>
              </>}
              {b.payment.checkoutUrl && <a className="go" href={b.payment.checkoutUrl}><span>{tr("Open {app} to pay", { app: b.payment.method })}</span><span>{money(b.total)}</span></a>}
              {b.payment.error && <span className="err">{b.payment.error}</span>}
              <button className="chip" disabled={busy !== null} onClick={() => act("check", "/check", undefined)}>{busy === "check" ? tr("Checking…") : tr("I've paid, check now")}</button>
            </>}
          </div>
        ))}
      </>}
    </>
  );
}
