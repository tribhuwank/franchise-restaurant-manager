"use client";
import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useEffect, useMemo, useRef, useState } from "react";
import { AREA_COLORS, LiveMap, type MapArea, type MapPin } from "@ng/ui/live-map";
import { Dish3D } from "@ng/ui/dish-3d";
import { API_URL } from "@ng/ui/api";
import { OrdersUnderWay } from "../../app-parts";
import { useOnReturn } from "@/lib/app-mode";
import { customerToken, methodLabel, remembered, rupees, shop, type Account, type Quote, type ShopItem, type ShopOutlet, type ShopWallet, type Track } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";
import { has, useAbout } from "@/lib/about";
import { AllergyNote, DishFacts } from "../../dish-facts";
import { DishPhoto, PhotoNote } from "../../dish-photo";

type Basket = Record<number, number>;
type Contact = { name: string; phone: string; address: string; note: string };

/** The menu, the basket and checkout for one outlet. */
export default function OrderPage() {
  const { t } = useShopT();
  const { outletId } = useParams<{ outletId: string }>();
  const router = useRouter();
  const [outlet, setOutlet] = useState<ShopOutlet | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [cat, setCat] = useState<string | null>(null);
  const [basket, setBasket] = useState<Basket>({});
  const [step, setStep] = useState<"menu" | "checkout">("menu");
  const [type, setType] = useState<"Delivery" | "Pickup">("Delivery");
  const [zoneId, setZoneId] = useState<number | null>(null);
  const [contact, setContact] = useState<Contact>({ name: "", phone: "", address: "", note: "" });
  const [pay, setPay] = useState("Cash");
  const [quote, setQuote] = useState<Quote | null>(null);
  const [busy, setBusy] = useState(false);
  const [spot, setSpot] = useState<{ lat: number; lng: number } | null>(null);
  const [locating, setLocating] = useState<string | null>(null);
  const [account, setAccount] = useState<Account | null>(null);
  const [wallet, setWallet] = useState<ShopWallet | null>(null);
  const [saveAddress, setSaveAddress] = useState(false);
  const [tip, setTip] = useState(0);
  const [viewing, setViewing] = useState<ShopItem | null>(null);
  const [label, setLabel] = useState("Home");
  const { refundDays, off } = useAbout(), wallets = has(off, "Regulars"), menuOnly = !!off && !has(off, "Online");
  function locate() {
    if (!navigator.geolocation) { setLocating(outlet?.needsPin ? t("This browser can't share a location. Tap the map instead.") : t("This browser can't share a location. The address is enough.")); return; }
    setLocating(t("Finding you…"));
    navigator.geolocation.getCurrentPosition(
      p => { setSpot({ lat: p.coords.latitude, lng: p.coords.longitude }); setLocating(null); },
      () => setLocating(outlet?.needsPin ? t("Location wasn't shared. Tap the map instead.") : t("Location wasn't shared. The address is enough.")),
      { enableHighAccuracy: true, timeout: 15_000 });
  }
  // One id per checkout, so pressing the button twice or retrying after a dropped connection places one order.
  const [clientOrderId, setClientOrderId] = useState(() => crypto.randomUUID());

  useEffect(() => {
    shop<ShopOutlet>(`/outlets/${outletId}`).then(o => {
      setOutlet(o);
      setCat(o.menu[0]?.category ?? null);
      const saved = remembered.get<Basket>(`basket.${o.id}`, {});
      setBasket(Object.fromEntries(Object.entries(saved).filter(([id]) => o.menu.some(m => m.id === Number(id)))));
      setContact(remembered.get<Contact>("contact", { name: "", phone: "", address: "", note: "" }));
      setZoneId(remembered.get<number | null>(`zone.${o.id}`, null));
      if (customerToken.get()) shop<Account>("/account").then(a => {
        // A signed-in customer's own name and number win over what this browser remembered.
        if (a.countryCode !== o.countryCode) return;
        setAccount(a);
        setContact(c => ({ ...c, name: a.name, phone: a.phone }));
      }).catch(() => {});
    }).catch(e => setError(e.message));
  }, [outletId]);

  useEffect(() => { if (account && wallets) shop<ShopWallet>("/account/wallet").then(setWallet).catch(() => {}); }, [account, wallets]);

  // Coming back to the page: ask again for prices, dishes and whether the restaurant is open, and keep the basket.
  const paying = useRef<string | null>(null);
  useOnReturn(() => {
    // They left to pay and came back without the payment page sending them on: the order is on its tracking page.
    if (paying.current) { router.replace(`/track/${paying.current}`); return; }
    shop<ShopOutlet>(`/outlets/${outletId}`).then(o => {
      setOutlet(o);
      setCat(c => o.menu.some(m => m.category === c) ? c : o.menu[0]?.category ?? null);
      setBasket(b => Object.fromEntries(Object.entries(b).filter(([id]) => o.menu.some(m => m.id === Number(id)))));
      setViewing(v => v && (o.menu.find(m => m.id === v.id) ?? null));
      setError(null);
    }).catch(() => {});
  });

  useEffect(() => { if (outlet) remembered.set(`basket.${outlet.id}`, basket); }, [outlet, basket]);

  const lines = useMemo(() => Object.entries(basket).filter(([, q]) => q > 0).map(([id, q]) => ({ menuItemId: Number(id), quantity: q })), [basket]);
  const count = lines.reduce((n, l) => n + l.quantity, 0);
  const itemsTotal = outlet ? lines.reduce((n, l) => n + (outlet.menu.find(m => m.id === l.menuItemId)?.price ?? 0) * l.quantity, 0) : 0;
  const zone = outlet?.zones.find(z => z.id === zoneId) ?? null;
  const delivery = type === "Delivery";

  const mapped = !!outlet && outlet.latitude !== null && outlet.longitude !== null && outlet.zones.some(z => z.shape || z.maxKm);

  // Ask the server for the exact bill whenever the basket or area changes.
  useEffect(() => {
    if (!outlet || step !== "checkout" || lines.length === 0) return;
    const at = delivery && spot && (mapped || zoneId !== null) ? { latitude: spot.lat, longitude: spot.lng } : {};
    const t = setTimeout(() => shop<Quote>(`/outlets/${outlet.id}/quote`, { method: "POST", body: { lines, zoneId: delivery ? zoneId : null, ...at } })
      .then(q => {
        setQuote(q);
        // With a spot shared, the area is the one the spot is in.
        if (delivery && spot && q.zoneId !== null && q.zoneId !== zoneId) setZoneId(q.zoneId);
      }).catch(e => setError(e.message)), 250);
    return () => clearTimeout(t);
  }, [outlet, step, lines, zoneId, delivery, spot, mapped]);

  const areas = useMemo<MapArea[]>(() => !outlet || outlet.latitude === null || outlet.longitude === null ? [] : outlet.zones.map((z, i) => ({
    label: z.name, color: AREA_COLORS[i % AREA_COLORS.length], points: z.shape,
    center: [outlet.latitude!, outlet.longitude!] as [number, number], radiusKm: z.maxKm ? z.maxKm / 1.4 : null })), [outlet]);
  const pins = useMemo<MapPin[]>(() => {
    const p: MapPin[] = [];
    if (outlet?.latitude != null && outlet.longitude != null) p.push({ lat: outlet.latitude, lng: outlet.longitude, kind: "outlet", label: outlet.name });
    if (spot) p.push({ lat: spot.lat, lng: spot.lng, kind: "drop", label: t("You") });
    return p;
  }, [outlet, spot, t]);

  if (error && !outlet) return <p className="err">{error}</p>;
  if (!outlet) return <p className="muted">{t("Loading the menu…")}</p>;

  const cats = [...new Set(outlet.menu.map(m => m.category))];
  const add = (id: number, d: number) => setBasket(b => ({ ...b, [id]: Math.max(0, Math.min(50, (b[id] ?? 0) + d)) }));
  const money = (n: number) => rupees(n, outlet.currency);
  const taxNote = outlet.taxMode === "Inclusive" ? t("Prices include {rate}% {tax}. No service charge.", { rate: outlet.taxRate * 100, tax: outlet.taxName }) : t("{rate}% {tax} is added at checkout.", { rate: outlet.taxRate * 100, tax: outlet.taxName });
  const set = (k: keyof Contact) => (e: { target: { value: string } }) => setContact(c => ({ ...c, [k]: e.target.value }));
  const ready = outlet.open && count > 0 && contact.name.trim().length >= 2 && contact.phone.trim().length >= 10
    && (!delivery || (zone !== null && (spot !== null || !outlet.needsPin) && contact.address.trim().length >= 5)) && !quote?.problem && !busy;

  async function place() {
    if (!outlet) return;
    setBusy(true); setError(null);
    try {
      remembered.set("contact", contact);
      if (zoneId) remembered.set(`zone.${outlet.id}`, zoneId);
      const t = await shop<Track>(`/outlets/${outlet.id}/orders`, { method: "POST", body: {
        type, lines, name: contact.name, phone: contact.phone, paymentMethod: pay, clientOrderId, tip: delivery ? tip : 0,
        zoneId: delivery ? zoneId : null, address: delivery ? contact.address : null, note: delivery ? contact.note : null,
        latitude: delivery ? spot?.lat ?? null : null, longitude: delivery ? spot?.lng ?? null : null,
      } });
      remembered.set(`basket.${outlet.id}`, {});
      if (account && delivery && saveAddress) await shop<Account>("/account/addresses", { method: "POST", body: {
        label, address: contact.address, note: contact.note || null, latitude: spot?.lat ?? null, longitude: spot?.lng ?? null } }).catch(() => {});
      const orders = remembered.get<string[]>("orders", []);
      remembered.set("orders", [t.code, ...orders.filter(c => c !== t.code)].slice(0, 20));
      if (t.payment?.status === "Pending" && t.payment.checkoutUrl) { paying.current = t.code; window.location.href = t.payment.checkoutUrl; }
      else router.push(`/track/${t.code}`);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
      setClientOrderId(crypto.randomUUID());
      setBusy(false);
    }
  }

  if (step === "menu") return (
    <>
      <OrdersUnderWay />
      <h1>{outlet.name}</h1>
      <p className="muted">{outlet.address ?? outlet.city} · {taxNote}</p>
      {!outlet.open && !menuOnly && <p className="card err">{t("This restaurant isn't taking online orders right now. You can still look at the menu.")}{outlet.orderHours && <><br />{t("Online orders {from} to {to}", { from: outlet.orderHours.slice(0, 5), to: outlet.orderHours.slice(6) })}</>}</p>}
      {menuOnly && <p className="card">{t("This is our menu. Order at the restaurant.")} <Link href={`/book/${outlet.id}`}>{t("Book a table")}</Link></p>}
      <div className="chips" role="tablist">
        {cats.map(c => <button key={c} role="tab" aria-selected={c === cat} className={`chip ${c === cat ? "on" : ""}`} onClick={() => setCat(c)}>{c}</button>)}
      </div>
      <PhotoNote dishes={outlet.menu.filter(m => m.category === cat)} />
      <AllergyNote phone={outlet.seller?.phone} />
      <div className="items">
        {outlet.menu.filter(m => m.category === cat).map(m => (
          <div key={m.id} className="card item">
            <DishPhoto dish={m} />
            <span className="what"><b>{m.name}</b><span className="muted">{money(m.price)}</span><DishFacts dish={m} />
              {m.ar && <button className="chip ar-chip" onClick={() => setViewing(m)} aria-label={t("See {name} in 3D and on your table", { name: m.name })}>{t("🍽 View in 3D")}</button>}</span>
            {menuOnly ? null : basket[m.id] ? (
              <span className="qty">
                <button aria-label={t("One less {name}", { name: m.name })} onClick={() => add(m.id, -1)}>−</button>
                <b aria-live="polite">{basket[m.id]}</b>
                <button aria-label={t("One more {name}", { name: m.name })} onClick={() => add(m.id, 1)}>+</button>
              </span>
            ) : <button className="add" onClick={() => add(m.id, 1)} aria-label={`Add ${m.name}`}>{t("Add")}</button>}
          </div>
        ))}
      </div>
      {viewing?.ar && (
        <div className="ar-sheet" role="dialog" aria-modal="true" aria-label={`${viewing.name} in 3D`}>
          <div className="ar-card">
            <div className="ar-head"><h2>{viewing.name}</h2><button className="chip" onClick={() => setViewing(null)}>{t("Close")}</button></div>
            <Dish3D src={API_URL + viewing.ar.modelUrl} alt={t("3D model of {name}", { name: viewing.name })} height={340}>
              <button slot="ar-button" className="ar-go">{t("📱 View on your table")}</button>
            </Dish3D>
            <p className="muted">{t("Drag to turn it. On your phone, tap “View on your table” and point the camera at your table to see it life-size.")}{viewing.ar.sizeCm ? ` ${t("About {n} cm across.", { n: Math.round(viewing.ar.sizeCm) })}` : ""}</p>
            {viewing.ar.aroma && <p><b>{t("Aroma")}</b><br />{viewing.ar.aroma}</p>}
            {viewing.ar.taste && <p><b>{t("Taste")}</b><br />{viewing.ar.taste}</p>}
            {(viewing.ar.spice != null || viewing.ar.portion) && <p className="muted">
              {viewing.ar.spice != null && <>{"🌶".repeat(Math.max(1, viewing.ar.spice))} {t(["Mild", "A little heat", "Hot", "Very hot"][viewing.ar.spice])}</>}
              {viewing.ar.spice != null && viewing.ar.portion && " · "}{viewing.ar.portion}</p>}
            {!menuOnly && <button className="go" style={{ width: "100%", display: "flex", justifyContent: "space-between" }} onClick={() => { add(viewing.id, 1); setViewing(null); }}><span>{t("Add to basket")}</span><span>{money(viewing.price)}</span></button>}
          </div>
        </div>
      )}
      {count > 0 && !menuOnly && (
        <div className="cta"><div>
          <button className="go" onClick={() => { setStep("checkout"); window.scrollTo(0, 0); }}>
            <span>{count === 1 ? t("1 item") : t("{n} items", { n: count })} · {t("Checkout")}</span><span>{money(itemsTotal)}</span>
          </button>
        </div></div>
      )}
    </>
  );

  return (
    <>
      <button className="chip" onClick={() => setStep("menu")}>{t("← Back to menu")}</button>
      <h1>{t("Your order from {name}", { name: outlet.name })}</h1>
      <div className="card rows">
        {lines.map(l => {
          const m = outlet.menu.find(x => x.id === l.menuItemId)!;
          return (
            <div key={l.menuItemId} className="item">
              <span><b>{m.name}</b><span className="muted">{t("{amount} each", { amount: money(m.price) })}</span></span>
              <span className="qty">
                <button aria-label={t("One less {name}", { name: m.name })} onClick={() => add(m.id, -1)}>−</button>
                <b>{l.quantity}</b>
                <button aria-label={t("One more {name}", { name: m.name })} onClick={() => add(m.id, 1)}>+</button>
              </span>
            </div>
          );
        })}
      </div>

      <h2>{t("Delivery or pickup")}</h2>
      <div className="chips">
        {(["Delivery", "Pickup"] as const).map(x => <button key={x} className={`chip ${type === x ? "on" : ""}`} onClick={() => setType(x)}>{x === "Delivery" ? t("Deliver to me") : t("I'll pick it up")}</button>)}
      </div>
      {delivery && (outlet.zones.length === 0 ? <p className="err">{t("This restaurant isn't delivering right now. Choose pickup.")}</p> : <>
        {(mapped || outlet.needsPin) && <>
          <p className="muted">{mapped ? t("Tap the map where we should deliver, or share your location. We'll pick your area and charge.") : t("Tap the map where we should deliver, or share your location, so the rider finds you.")}</p>
          <LiveMap pins={pins} areas={areas} height={240} label={t("Tap where we should deliver")} onPick={(lat, lng) => { setSpot({ lat, lng }); setLocating(null); }} />
          {mapped && spot && quote && (quote.zoneId !== null
            ? <p className="muted">{t("📍 Your spot is in")} <b>{outlet.zones.find(z => z.id === quote.zoneId)?.name}</b>{quote.km !== null ? `, ${t("about {n} km by road", { n: quote.km })}` : ""}.</p>
            : quote.problem && <p className="err">{quote.problem}</p>)}
        </>}
        <p className="muted">{mapped ? t("Or pick your area:") : t("How far are you from {name}?", { name: outlet.name })}</p>
        {outlet.zones.map(z => (
          <label key={z.id} className={`radio ${zoneId === z.id ? "on" : ""}`}>
            <input type="radio" name="zone" checked={zoneId === z.id} onChange={() => setZoneId(z.id)} style={{ width: "auto", minHeight: 0 }} />
            <span style={{ flex: 1 }}>{z.name}<br /><span className="muted">{t("About {n} min", { n: z.minutes })} · {t("minimum {amount}", { amount: money(z.minOrder) })}</span></span>
            <b>{z.fee > 0 || z.feePerKm > 0 ? `${money(z.fee)}${z.feePerKm > 0 ? ` + ${money(z.feePerKm)}/km` : ""}` : t("Free")}</b>
          </label>
        ))}
        {account && account.addresses.length > 0 && <>
          <p className="muted">{t("Your saved addresses")}</p>
          <div className="chips">
            {account.addresses.map(a => (
              <button key={a.id} type="button" className={`chip ${contact.address === a.address ? "on" : ""}`} onClick={() => {
                setContact(c => ({ ...c, address: a.address, note: a.note ?? "" }));
                setSpot(a.latitude != null && a.longitude != null ? { lat: a.latitude, lng: a.longitude } : null);
              }}>{a.label}</button>
            ))}
          </div>
        </>}
        <label className="field">{t("Delivery address")}
          <textarea value={contact.address} onChange={set("address")} maxLength={200} autoComplete="street-address" placeholder={t("House, street, area")} />
        </label>
        <label className="field">{t("Directions for the rider")} <span className="muted" style={{ fontWeight: 400 }}>{t("(optional)")}</span>
          <input value={contact.note} onChange={set("note")} maxLength={200} placeholder={t("Landmark, gate colour, floor")} />
        </label>
        <button type="button" className={`chip ${spot ? "on" : ""}`} onClick={locate}>{spot ? t("📍 Location shared with the rider") : t("📍 Share my location with the rider")}</button>
        {locating && <p className="muted">{locating}</p>}
        {outlet.needsPin && !spot && <p className="muted"><b>{t("Mark your place on the map to order delivery.")}</b></p>}
        {account && !account.addresses.some(a => a.address === contact.address.trim()) && contact.address.trim().length >= 5 && <>
          <label className="radio" style={{ marginTop: 12 }}>
            <input type="checkbox" checked={saveAddress} onChange={e => setSaveAddress(e.target.checked)} style={{ width: "auto", minHeight: 0 }} />
            <span>{t("Save this address to my account")}</span>
          </label>
          {saveAddress && <div className="chips">
            {["Home", "Work", "Other"].map(l => <button key={l} type="button" className={`chip ${label === l ? "on" : ""}`} onClick={() => setLabel(l)}>{t(l)}</button>)}
          </div>}
        </>}
      </>)}

      <h2>{t("Your details")}</h2>
      {account ? <p className="muted">{t("Signed in as {name}.", { name: account.name })} {t("This order will show in")} <a href="/account">{t("your account")}</a>.</p>
        : <p className="muted"><a href="/account">{t("Sign in")}</a> {t("to save addresses and see your past orders.")}</p>}
      <label className="field">{t("Name")}<input value={contact.name} onChange={set("name")} maxLength={80} autoComplete="name" /></label>
      <label className="field">{t("Mobile number")}<input value={contact.phone} onChange={set("phone")} inputMode="tel" autoComplete="tel" maxLength={16}
        placeholder={outlet.countryCode === "NP" ? "98XXXXXXXX" : t("10-digit mobile")} /></label>

      {delivery && outlet.tipChoices && outlet.tipChoices.length > 0 && <>
        <h2>{t("Tip your rider")}</h2>
        <p className="muted">{t("Your rider gets all of it.")}</p>
        <div className="chips">
          {[0, ...outlet.tipChoices].map(n => <button key={n} type="button" className={`chip ${tip === n ? "on" : ""}`} onClick={() => setTip(n)}>{n === 0 ? t("No tip") : money(n)}</button>)}
        </div>
      </>}

      <h2>{t("Payment")}</h2>
      {outlet.paymentMethods.map(m => (
        <label key={m} className={`radio ${pay === m ? "on" : ""}`}>
          <input type="radio" name="pay" checked={pay === m} onChange={() => setPay(m)} style={{ width: "auto", minHeight: 0 }} />
          <span>{t(methodLabel(m, delivery))}</span>
        </label>
      ))}
      {wallet && wallet.balance > 0 && (() => {
        const due = quote ? quote.total + (delivery ? tip : 0) : 0;
        const short = quote !== null && wallet.balance < due;
        return <label className={`radio ${pay === "Wallet" ? "on" : ""}`}>
          <input type="radio" name="pay" checked={pay === "Wallet"} disabled={short} onChange={() => setPay("Wallet")} style={{ width: "auto", minHeight: 0 }} />
          <span>{t("Nepali Grains wallet")} · {t("{amount} left", { amount: rupees(wallet.balance, wallet.currency) })}{short ? ` (${t("not enough for this order")})` : ""}</span>
        </label>;
      })()}
      {pay === "Wallet" && account && contact.phone.replace(/\D/g, "").slice(-10) !== account.phone && <p className="err">{t("Use your account's number ({phone}) to pay from your wallet.", { phone: account.phone })}</p>}

      <h2>{t("Bill")}</h2>
      <div className="card rows">
        {quote ? <>
          <div className="row"><span>{t("Items")}</span><span>{money(quote.items)}</span></div>
          {delivery && <div className="row"><span>{t("Delivery charge")}</span><span>{money(quote.deliveryFee)}</span></div>}
          {outlet.taxMode === "Exclusive" && <div className="row"><span>{outlet.taxName} {outlet.taxRate * 100}%</span><span>{money(quote.tax)}</span></div>}
          {delivery && tip > 0 && <div className="row"><span>{t("Tip for the rider")}</span><span>{money(tip)}</span></div>}
          <div className="row total"><span>{t("To pay")}</span><span>{money(quote.total + (delivery ? tip : 0))}</span></div>
          {outlet.taxMode === "Inclusive" && <span className="muted">{t("Includes {tax} of {amount}.", { tax: outlet.taxName, amount: money(quote.tax) })}</span>}
          {quote.problem && <span className="err">{quote.problem}</span>}
        </> : <span className="muted">{t("Working out your bill…")}</span>}
      </div>
      {outlet.seller && <p className="muted before-pay">{t("Sold by {name}.", { name: [outlet.seller.name, outlet.seller.address].filter(Boolean).join(", ") })}</p>}
      <p className="muted before-pay">{pay === "Cash" ? t("You can cancel free on your order page until cooking starts.") : t("You can cancel free until you pay. After that, call the restaurant.")} {t("Refunds are sent within {n} days.", { n: refundDays })} <Link href="/terms">{t("Terms")}</Link> · <Link href="/privacy">{t("How we use your details")}</Link></p>
      {error && <p className="err" role="alert">{error}</p>}
      <div className="cta"><div>
        <button className="go" disabled={!ready} onClick={place}>
          <span>{busy ? t("Placing your order…") : pay === "Cash" ? t("Place order") : t("Pay with {method}", { method: t(methodLabel(pay, delivery)) })}</span><span>{quote ? money(quote.total + (delivery ? tip : 0)) : ""}</span>
        </button>
      </div></div>
    </>
  );
}
