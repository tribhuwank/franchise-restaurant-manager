"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { LiveMap, type MapPin } from "@/components/live-map";
import { canNotify, notifyMe, rupees, shop, type Track } from "@/lib/shop";

function Stars({ value, onChange, label }: { value: number; onChange: (n: number) => void; label: string }) {
  return (
    <div className="stars" role="radiogroup" aria-label={label}>
      {[1, 2, 3, 4, 5].map(n => (
        <button key={n} type="button" role="radio" aria-checked={value === n} aria-label={`${n} star${n === 1 ? "" : "s"}`}
          className={n <= value ? "" : "off"} onClick={() => onChange(n)}>★</button>
      ))}
    </div>
  );
}

/** Stars for the food and the rider, once the order is finished. */
function RateOrder({ t, onDone }: { t: Track; onDone: (t: Track) => void }) {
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
      <b>How was your order?</b>
      <span className="muted">The food</span>
      <Stars value={food} onChange={setFood} label="Stars for the food" />
      {delivered && <><span className="muted">Rider {t.delivery?.riderName}</span><Stars value={rider} onChange={setRider} label="Stars for the rider" /></>}
      <label className="field">Anything to tell the restaurant? <span className="muted" style={{ fontWeight: 400 }}>(optional)</span>
        <textarea value={comment} onChange={e => setComment(e.target.value)} maxLength={500} />
      </label>
      {error && <span className="err" role="alert">{error}</span>}
      <button className="go" disabled={food === 0 || busy} onClick={send}><span>{busy ? "Sending…" : "Send rating"}</span><span /></button>
    </div>
  );
}

const time = (d: Date) => d.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });

/** The customer's tracking page: the link they keep after ordering. */
export default function TrackPage() {
  const { code } = useParams<{ code: string }>();
  const [t, setT] = useState<Track | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [pushKey, setPushKey] = useState<string | null>(null);
  const [notify, setNotify] = useState<"off" | "on" | "denied" | "busy">("off");
  useEffect(() => { canNotify().then(setPushKey); }, []);
  async function turnOn() {
    if (!pushKey) return;
    setNotify("busy");
    try { setNotify(await notifyMe(code, pushKey)); } catch { setNotify("off"); setError("Couldn't turn on notifications in this browser."); }
  }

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
    load();
    const id = setInterval(load, 10_000);
    return () => { stop = true; clearInterval(id); };
  }, [code]);

  if (!t) return error ? <><h1>Order not found</h1><p className="muted">Check the link, or <Link href="/order">start a new order</Link>.</p></> : <p className="muted">Loading your order…</p>;

  const money = (n: number) => rupees(n, t.currency);
  const steps = t.steps;
  const now = t.step;
  const done = steps[steps.length - 1].at !== null;
  const cancelled = t.status === "Cancelled";
  const failed = t.delivery?.status === "Failed";
  const waitingPay = t.status === "AwaitingPayment";
  const due = t.etaAt ? new Date(t.etaAt) : null;
  const pins: MapPin[] = [];
  if (t.map?.outletLat != null && t.map.outletLng != null) pins.push({ lat: t.map.outletLat, lng: t.map.outletLng, kind: "outlet", label: t.outletName });
  if (t.map?.dropLat != null && t.map.dropLng != null) pins.push({ lat: t.map.dropLat, lng: t.map.dropLng, kind: "drop", label: "You" });
  if (t.map?.riderLat != null && t.map.riderLng != null) pins.push({ lat: t.map.riderLat, lng: t.map.riderLng, kind: "rider", label: t.delivery?.riderName ? `Rider ${t.delivery.riderName}` : "Your rider" });
  const showMap = !done && !cancelled && !failed && t.delivery?.status === "OnTheWay" && pins.length > 0;
  async function cancel() {
    if (!window.confirm("Cancel this order?")) return;
    try { setT(await shop<Track>(`/track/${code}/cancel`, { method: "POST" })); } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
  }

  return (
    <>
      <p className="muted">Order #{t.number} · {t.outletName}, {t.outletCity}</p>
      <h1>{cancelled ? "This order was cancelled" : failed ? "We couldn't deliver this order" : waitingPay ? "Waiting for your payment"
        : done ? (t.type === "Delivery" ? "Delivered. Enjoy your meal!" : "Collected. Enjoy your meal!") : `Thanks${t.name ? `, ${t.name}` : ""}! ${steps[now].label}`}</h1>
      {!cancelled && !failed && !waitingPay && !done && due && <p className="big">{t.type === "Delivery" ? "Arriving by" : "Ready by"} {time(due)}</p>}
      {t.late && !done && <p className="muted">Running a little late. Sorry! You can call the restaurant below.</p>}
      {failed && t.delivery?.failReason !== "Cancelled by the customer" && <p>The restaurant will call you. If you paid online, the money will be returned.</p>}
      {error && <p className="err" role="alert">{error}</p>}
      {pushKey && !done && !cancelled && !failed && (notify === "on"
        ? <p className="muted">🔔 We&apos;ll tell you on this device when your order moves on.</p>
        : notify === "denied" ? <p className="muted">Notifications are blocked for this site in your browser settings. This page still updates by itself.</p>
        : <button className="chip" onClick={turnOn} disabled={notify === "busy"}>🔔 Tell me when it&apos;s on the way</button>)}
      {(t.outletPhone || t.delivery?.riderPhone) && !done && !cancelled && (
        <div className="chips">
          {t.delivery?.riderPhone && <a className="chip on" href={`tel:${t.delivery.riderPhone}`}>📞 Call rider{t.delivery.riderName ? ` ${t.delivery.riderName}` : ""}</a>}
          {t.outletPhone && <a className="chip" href={`tel:${t.outletPhone}`}>📞 Call restaurant</a>}
        </div>
      )}

      {waitingPay && t.payment && (
        <div className="card">
          {t.payment.status === "Failed"
            ? <p className="err">{t.payment.error ?? "The payment didn't go through."} Nothing was charged. Please order again and choose another way to pay.</p>
            : <>
              <p>Your order goes to the kitchen as soon as {t.payment.method} confirms the payment of <b>{money(t.total + t.tip)}</b>.</p>
              {t.payment.checkoutUrl && <a className="go" href={t.payment.checkoutUrl}><span>Pay with {t.payment.method}</span><span>{money(t.total + t.tip)}</span></a>}
              {/* eslint-disable-next-line @next/next/no-img-element */}
              {t.payment.qrImageUrl && <><img className="qr" src={t.payment.qrImageUrl} alt={`${t.payment.method} QR code`} /><p className="muted" style={{ textAlign: "center" }}>Scan with any UPI app, or save it and open it from your UPI app.</p></>}
              <p className="muted">This page updates by itself once you&apos;ve paid.</p>
            </>}
        </div>
      )}

      {showMap && <>
        <LiveMap pins={pins} />
        {t.map?.riderAt ? <p className="muted">Rider&apos;s position from {time(new Date(t.map.riderAt))}. Updates by itself.</p>
          : <p className="muted">Your rider&apos;s position will show once their phone shares it.</p>}
      </>}
      {!cancelled && !waitingPay && (
        <ol className="steps" aria-label="Order progress">
          {steps.map((s, i) => (
            <li key={s.label} className={i < now || done ? "done" : i === now ? "now" : ""} aria-current={i === now ? "step" : undefined}>
              <span>{s.label}{s.at && <span className="muted" style={{ fontWeight: 400 }}> · {time(new Date(s.at))}</span>}</span>
            </li>
          ))}
        </ol>
      )}

      {t.delivery && (
        <div className="card rows">
          <b>Delivering to</b><span>{t.delivery.address}</span>
          {t.delivery.riderName && <span className="muted">Your rider: {t.delivery.riderName}</span>}
        </div>
      )}

      <h2>Your order</h2>
      <div className="card rows">
        {t.lines.map(l => <div key={l.menuItemId} className="row"><span>{l.quantity} × {l.name}</span><span>{money(l.unitPrice * l.quantity)}</span></div>)}
        {t.deliveryFee > 0 && <div className="row"><span>Delivery charge</span><span>{money(t.deliveryFee)}</span></div>}
        {t.tip > 0 && <div className="row"><span>Tip for the rider</span><span>{money(t.tip)}</span></div>}
        <div className="row total"><span>{t.paymentMethod === "Cash" ? (t.type === "Delivery" ? "Pay the rider" : "Pay at the counter") : "Total"}</span><span>{money(t.total + t.tip)}</span></div>
        <span className="muted">{t.paymentMethod === "Cash" ? "Cash" : t.paymentMethod}{t.payment?.status === "Paid" && t.paymentMethod !== "Cash" ? " · paid" : ""}</span>
      </div>
      {t.canRate && <RateOrder t={t} onDone={setT} />}
      <p className="muted">Something wrong with this order? <Link href={`/help?order=${t.code}`}>Tell us</Link> and we&apos;ll put it right.</p>
      {t.rating && <div className="card rows">
        <b>Thanks for rating this order</b>
        <span>Food {"★".repeat(t.rating.food)}{t.rating.rider ? ` · Rider ${"★".repeat(t.rating.rider)}` : ""}</span>
        {t.rating.comment && <span className="muted">“{t.rating.comment}”</span>}
      </div>}
      {t.canCancel && <button className="chip" style={{ marginTop: 16 }} onClick={cancel}>Cancel order</button>}
      <p className="muted">Keep this page to follow your order. <Link href={`/order/${t.outletId}`}>Order again</Link></p>
    </>
  );
}
