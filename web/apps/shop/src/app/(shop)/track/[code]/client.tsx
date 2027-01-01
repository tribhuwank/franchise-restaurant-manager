"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { OrderReceipt } from "./receipt";
import { LiveMap, type MapPin } from "@ng/ui/live-map";
import { InstallCard } from "../../app-parts";
import { useOnReturn } from "@/lib/app-mode";
import { has, useAbout } from "@/lib/about";
import { canNotify, notifyMe, rupees, shop, type Track } from "@/lib/shop";
import { callNumbers, refundPlace, refundWords } from "@/lib/refund";
import { dateLocale, useShopT } from "@/lib/shop-i18n";

function Stars({ value, onChange, label }: { value: number; onChange: (n: number) => void; label: string }) {
  const { t } = useShopT();
  return (
    <div className="stars" role="radiogroup" aria-label={label}>
      {[1, 2, 3, 4, 5].map(n => (
        <button key={n} type="button" role="radio" aria-checked={value === n} aria-label={n === 1 ? t("1 star") : t("{n} stars", { n })}
          className={n <= value ? "" : "off"} onClick={() => onChange(n)}>★</button>
      ))}
    </div>
  );
}

/** Stars for the food and the rider, once the order is finished. */
function RateOrder({ t, onDone }: { t: Track; onDone: (t: Track) => void }) {
  const { t: tr } = useShopT();
  const [food, setFood] = useState(0);
  const [rider, setRider] = useState(0);
  const [comment, setComment] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const delivered = t.type === "Delivery" && t.delivery?.riderName != null;
  async function send() {
    setBusy(true); setError(null);
    try {
      onDone(await shop<Track>(`/track/${t.code}/rate`, { method: "POST", body: { food, rider: delivered && rider > 0 ? rider : null, comment: comment.trim() || null } }));
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); setBusy(false); }
  }
  return (
    <div className="card rows">
      <b>{tr("How was your order?")}</b>
      <span className="muted">{tr("The food")}</span>
      <Stars value={food} onChange={setFood} label={tr("Stars for the food")} />
      {delivered && <><span className="muted">{tr("Rider {name}", { name: t.delivery?.riderName ?? "" })}</span><Stars value={rider} onChange={setRider} label={tr("Stars for the rider")} /></>}
      <label className="field">{tr("Anything to tell the restaurant?")} <span className="muted" style={{ fontWeight: 400 }}>{tr("(optional)")}</span>
        <textarea value={comment} onChange={e => setComment(e.target.value)} maxLength={500} />
      </label>
      {error && <span className="err" role="alert">{error}</span>}
      <button className="go" disabled={food === 0 || busy} onClick={send}><span>{busy ? tr("Sending…") : tr("Send rating")}</span><span /></button>
    </div>
  );
}

/** Money coming back: how much, to where, how far it has got and since when. */
function Refunds({ t }: { t: Track }) {
  const { t: tr, lang } = useShopT();
  if (!t.refunds.length) return null;
  return (
    <section className="card rows" style={{ marginBottom: 12 }} aria-label={tr("Your refund")}>
      <b>{tr("Your refund")}</b>
      {t.refunds.map((r, i) => (
        <div key={i} className="rows" style={{ gap: 2 }}>
          <div className="row total"><span className={r.status === "Failed" ? "err" : ""}>{tr(refundWords(r.status).title)}</span><span>{rupees(r.amount, t.currency)}</span></div>
          <span className="muted">{tr(refundPlace(r.method))} · {new Date(r.at).toLocaleString(dateLocale(lang), { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })}</span>
          <span className="muted">{tr(refundWords(r.status).body)}</span>
        </div>
      ))}
    </section>
  );
}

const time = (d: Date) => d.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });

/** The customer's tracking page: the link they keep after ordering. */
export default function TrackPage() {
  const { t: tr } = useShopT();
  const { code } = useParams<{ code: string }>();
  const regulars = has(useAbout().off, "Regulars");
  const [t, setT] = useState<Track | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [pushKey, setPushKey] = useState<string | null>(null);
  const [notify, setNotify] = useState<"off" | "on" | "denied" | "busy">("off");
  useEffect(() => { canNotify().then(setPushKey); }, []);
  async function turnOn() {
    if (!pushKey) return;
    setNotify("busy");
    try { setNotify(await notifyMe(code, pushKey)); } catch { setNotify("off"); setError(tr("Couldn't turn on notifications in this browser.")); }
  }

  const refresh = useRef(() => {});
  useOnReturn(() => refresh.current());
  useEffect(() => {
    let stop = false;
    let current: Track | null = null;
    const load = async () => {
      try {
        // While a wallet payment is open, ask the provider too, in case the customer paid but didn't come back here.
        const pending = current?.payment?.status === "Pending";
        const next = await shop<Track>(`/track/${code}${pending ? "/check" : ""}`, pending ? { method: "POST" } : undefined);
        if (!stop) { current = next; setT(next); setError(null); }
      } catch (e) { if (!stop) setError(e instanceof Error ? e.message : String(e)); }
    };
    refresh.current = load;
    load();
    const id = setInterval(load, 10_000);
    return () => { stop = true; clearInterval(id); };
  }, [code]);

  if (!t) return error ? <><h1>{tr("Order not found")}</h1><p className="muted">{tr("Check the link, or")} <Link href="/order">{tr("start a new order")}</Link>.</p></> : <p className="muted">{tr("Loading your order…")}</p>;

  const money = (n: number) => rupees(n, t.currency);
  const steps = t.steps;
  const now = t.step;
  const done = steps[steps.length - 1].at !== null;
  const cancelled = t.status === "Cancelled";
  const failed = t.delivery?.status === "Failed";
  const waitingPay = t.status === "AwaitingPayment";
  const call = callNumbers(t);
  const due = t.etaAt ? new Date(t.etaAt) : null;
  const pins: MapPin[] = [];
  if (t.map?.outletLat != null && t.map.outletLng != null) pins.push({ lat: t.map.outletLat, lng: t.map.outletLng, kind: "outlet", label: t.outletName });
  if (t.map?.dropLat != null && t.map.dropLng != null) pins.push({ lat: t.map.dropLat, lng: t.map.dropLng, kind: "drop", label: tr("You") });
  if (t.map?.riderLat != null && t.map.riderLng != null) pins.push({ lat: t.map.riderLat, lng: t.map.riderLng, kind: "rider", label: t.delivery?.riderName ? tr("Rider {name}", { name: t.delivery.riderName }) : tr("Your rider") });
  const showMap = !done && !cancelled && !failed && t.delivery?.status === "OnTheWay" && pins.length > 0;
  async function cancel() {
    if (!window.confirm(tr("Cancel this order?"))) return;
    try { setT(await shop<Track>(`/track/${code}/cancel`, { method: "POST" })); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }

  return (
    <>
      <p className="muted">{tr("Order #{n}", { n: t.number })} · {t.outletName}, {t.outletCity}</p>
      <h1>{cancelled ? tr("This order was cancelled") : failed ? tr("We couldn't deliver this order") : waitingPay ? tr("Waiting for your payment")
        : done ? (t.type === "Delivery" ? tr("Delivered. Enjoy your meal!") : tr("Collected. Enjoy your meal!")) : `${t.name ? tr("Thanks, {name}!", { name: t.name }) : tr("Thanks!")} ${tr(steps[now].label)}`}</h1>
      {!cancelled && !failed && !waitingPay && !done && due && <p className="big">{t.type === "Delivery" ? tr("Arriving by {time}", { time: time(due) }) : tr("Ready by {time}", { time: time(due) })}</p>}
      {t.late && !done && <p className="muted">{tr("Running a little late. Sorry! You can call the restaurant below.")}</p>}
      {failed && t.delivery?.failReason !== "Cancelled by the customer" && <p>{tr("The restaurant will call you.")}</p>}
      {error && <p className="err" role="alert">{error}</p>}
      {pushKey && !done && !cancelled && !failed && (notify === "on"
        ? <p className="muted">{tr("🔔 We'll tell you on this device when your order moves on.")}</p>
        : notify === "denied" ? <p className="muted">{tr("Notifications are blocked for this site in your browser settings. This page still updates by itself.")}</p>
        : <button className="chip" onClick={turnOn} disabled={notify === "busy"}>{tr("🔔 Tell me when it's on the way")}</button>)}
      <Refunds t={t} />
      {(call.restaurant || call.rider) && (
        <div className="chips">
          {call.rider && <a className="chip on" href={`tel:${call.rider}`}>{tr("📞 Call rider")}{t.delivery?.riderName ? ` ${t.delivery.riderName}` : ""}</a>}
          {call.restaurant && <a className="chip" href={`tel:${call.restaurant}`}>{tr("📞 Call restaurant")}</a>}
        </div>
      )}

      {waitingPay && t.payment && (
        <div className="card">
          {t.payment.status === "Failed"
            ? <p className="err">{t.payment.error ?? tr("The payment didn't go through.")} {tr("Nothing was charged. Please order again and choose another way to pay.")}</p>
            : <>
              <p>{tr("Your order goes to the kitchen as soon as {method} confirms the payment of {amount}.", { method: t.payment.method, amount: money(t.total + t.tip) })}</p>
              {t.payment.checkoutUrl && <a className="go" href={t.payment.checkoutUrl}><span>{tr("Pay with {method}", { method: t.payment.method })}</span><span>{money(t.total + t.tip)}</span></a>}
              {/* eslint-disable-next-line @next/next/no-img-element */}
              {t.payment.qrImageUrl && <><img className="qr" src={t.payment.qrImageUrl} alt={tr("{method} QR code", { method: t.payment.method })} /><p className="muted" style={{ textAlign: "center" }}>{tr("Scan with any UPI app, or save it and open it from your UPI app.")}</p></>}
              <p className="muted">{tr("This page updates by itself once you've paid.")}</p>
            </>}
        </div>
      )}

      {showMap && <>
        <LiveMap pins={pins} />
        {t.map?.riderAt ? <p className="muted">{tr("Rider's position from {time}. Updates by itself.", { time: time(new Date(t.map.riderAt)) })}</p>
          : <p className="muted">{tr("Your rider's position will show once their phone shares it.")}</p>}
      </>}
      {!cancelled && !waitingPay && (
        <ol className="steps" aria-label={tr("Order progress")}>
          {steps.map((s, i) => (
            <li key={s.label} className={i < now || done ? "done" : i === now ? "now" : ""} aria-current={i === now ? "step" : undefined}>
              <span>{tr(s.label)}{s.at && <span className="muted" style={{ fontWeight: 400 }}> · {time(new Date(s.at))}</span>}</span>
            </li>
          ))}
        </ol>
      )}

      {t.delivery && (
        <div className="card rows">
          <b>{tr("Delivering to")}</b><span>{t.delivery.address}</span>
          {t.delivery.riderName && <span className="muted">{tr("Your rider: {name}", { name: t.delivery.riderName })}</span>}
        </div>
      )}

      <h2>{tr("Your order")}</h2>
      <div className="card rows">
        {t.lines.map(l => <div key={l.menuItemId} className="row"><span>{l.quantity} × {l.name}</span><span>{money(l.unitPrice * l.quantity)}</span></div>)}
        {t.deliveryFee > 0 && <div className="row"><span>{tr("Delivery charge")}</span><span>{money(t.deliveryFee)}</span></div>}
        {t.tip > 0 && <div className="row"><span>{tr("Tip for the rider")}</span><span>{money(t.tip)}</span></div>}
        <div className="row total"><span>{t.paymentMethod === "Cash" ? (t.type === "Delivery" ? tr("Pay the rider") : tr("Pay at the counter")) : tr("Total")}</span><span>{money(t.total + t.tip)}</span></div>
        <span className="muted">{tr(t.paymentMethod)}{t.payment?.status === "Paid" && t.paymentMethod !== "Cash" ? ` · ${tr("paid")}` : ""}</span>
      </div>
      {!waitingPay && <OrderReceipt t={t} />}
      {/* Only where there's an install button: an iPhone app starts empty, so it couldn't show this order. */}
      <InstallCard steps={false} />
      {t.canRate && <RateOrder t={t} onDone={setT} />}
      {regulars && <p className="muted">{tr("Something wrong with this order?")} <Link href={`/help?order=${t.code}`}>{tr("Tell us")}</Link> {tr("and we'll put it right.")}</p>}
      {t.rating && <div className="card rows">
        <b>{tr("Thanks for rating this order")}</b>
        <span>{tr("Food")} {"★".repeat(t.rating.food)}{t.rating.rider ? ` · ${tr("Rider")} ${"★".repeat(t.rating.rider)}` : ""}</span>
        {t.rating.comment && <span className="muted">“{t.rating.comment}”</span>}
      </div>}
      {t.canCancel && <button className="chip" style={{ marginTop: 16 }} onClick={cancel}>{tr("Cancel order")}</button>}
      <p className="muted">{tr("Keep this page to follow your order.")} <Link href={`/order/${t.outletId}`}>{tr("Order again")}</Link></p>
    </>
  );
}
