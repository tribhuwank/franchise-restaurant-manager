"use client";
import { Suspense, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "next/navigation";
import { call, Refused } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { DishArt, Empty, Loading, money, Sheet, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { CASH, PayMethod, payBody, payReady, payWords, type Pay } from "@ng/ui/pay-method";

type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean; photoUrl?: string | null };
type Dash = { topDishes: { name: string; quantity: number }[] };
type Discount = { id: number; name: string; kind: string; value: number; minSpend: number; managerOnly: boolean };
type Table = { id: number; name: string; seats: number; active: boolean; tab: { id: number; covers: number; total: number } | null };
type Quote = { subtotal: number; tax: number; total: number; currency: string };
type Customer = { id: number; name: string | null; phone: string; points: number; pointsValue: number; canRedeem: boolean };
type Placed = { id: number; number: number; total: number; currency: string; paymentMethod: string; discount: number; discountLabel: string | null; tableName: string | null };
type Line = { item: MenuItem; qty: number };

const SORTS = ["Popular", "A to Z", "Price"] as const;

/** Take an order at the counter: pick dishes from the menu, choose takeaway or a table, take the money. Goes straight to the kitchen. */
export default function TillPage() {
  return <Suspense><ForTable /></Suspense>;
}

/** "Add dishes" on a table opens this page with ?table=, so the order goes to that table. */
function ForTable() {
  const table = Number(useSearchParams().get("table")) || null;
  return <Till key={table} start={table} />;
}

function Till({ start }: { start: number | null }) {
  const scope = useOutletScope();
  // A table manager takes orders for tables only; the counter sells everything else.
  const tablesOnly = scope.role === "TableManager";
  const id = scope.outletId;
  const menu = useLoad<MenuItem[]>(id ? `/api/outlets/${id}/menu` : null);
  const dash = useLoad<Dash>(id && scope.manager ? `/api/outlets/${id}/dashboard?period=Days30` : null);
  const offers = useLoad<Discount[]>(id && !tablesOnly && scope.has("Regulars") ? `/api/outlets/${id}/discounts` : null);
  const tables = useLoad<Table[]>(id ? `/api/outlets/${id}/tables` : null);
  const toast = useToast();
  const [cat, setCat] = useState("All");
  const [q, setQ] = useState("");
  const [sort, setSort] = useState<(typeof SORTS)[number]>("Popular");
  const [lines, setLines] = useState<Line[]>([]);
  const [type, setType] = useState<"Takeaway" | "DineIn">(tablesOnly || start ? "DineIn" : "Takeaway");
  const [tableId, setTableId] = useState<number | null>(start);
  const [quote, setQuote] = useState<Quote | null>(null);
  const [paying, setPaying] = useState(false);
  const [placed, setPlaced] = useState<Placed | null>(null);
  // On a phone the "View order" bar steps aside once the order itself is on screen.
  const [panelSeen, setPanelSeen] = useState(false);
  const [panel, setPanel] = useState<HTMLElement | null>(null);
  useEffect(() => {
    if (!panel) return;
    const io = new IntersectionObserver(([e]) => setPanelSeen(e.isIntersecting), { rootMargin: "0px 0px -160px 0px" });
    io.observe(panel);
    return () => io.disconnect();
  }, [panel]);

  const popular = useMemo(() => new Map((dash.data?.topDishes ?? []).map((d, i) => [d.name, i])), [dash.data]);
  const cats = useMemo(() => ["All", ...Array.from(new Set((menu.data ?? []).map(m => m.category)))], [menu.data]);
  const shown = useMemo(() => {
    let list = (menu.data ?? []).filter(m => (cat === "All" || m.category === cat) && m.name.toLowerCase().includes(q.trim().toLowerCase()));
    list = [...list].sort(sort === "A to Z" ? (a, b) => a.name.localeCompare(b.name) : sort === "Price" ? (a, b) => a.price - b.price
      : (a, b) => (popular.get(a.name) ?? 99) - (popular.get(b.name) ?? 99) || a.name.localeCompare(b.name));
    return list.sort((a, b) => Number(b.available) - Number(a.available));
  }, [menu.data, cat, q, sort, popular]);

  const refreshQuote = (next: Line[]) => {
    setLines(next);
    if (!id || next.length === 0) { setQuote(null); return; }
    call<Quote>(`/api/shop/outlets/${id}/quote`, { method: "POST", body: JSON.stringify({ lines: next.map(l => ({ menuItemId: l.item.id, quantity: l.qty })), zoneId: null }) })
      .then(setQuote).catch(() => setQuote(null));
  };
  const add = (m: MenuItem) => {
    if (!m.available) { toast.show(`${m.name} is switched off for now.`, true); return; }
    const has = lines.find(l => l.item.id === m.id);
    refreshQuote(has ? lines.map(l => l.item.id === m.id ? { ...l, qty: l.qty + 1 } : l) : [...lines, { item: m, qty: 1 }]);
  };
  const change = (mid: number, by: number) => refreshQuote(lines.map(l => l.item.id === mid ? { ...l, qty: l.qty + by } : l).filter(l => l.qty > 0));
  const items = lines.reduce((s, l) => s + l.qty, 0);
  const cur = menu.data?.[0]?.currency ?? (scope.outlet?.countryCode === "IN" ? "INR" : "NPR");
  const taxNote = cur === "NPR" ? "VAT 13% (in prices)" : "GST 5%";
  const table = tables.data?.find(t => t.id === tableId);

  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (!menu.data) return menu.error ? <p className="err">{menu.error}</p> : <Loading what="Loading the menu" />;

  return (
    <div className="o-till">
      <section>
        <h1 className="sr-only">Take orders</h1>
        <div className="o-till-bar">
          <div className="o-tabs" role="tablist" aria-label="Menu categories">
            {cats.map(c => <button key={c} type="button" role="tab" aria-selected={cat === c} onClick={() => setCat(c)}>{c === "All" ? "All menu" : c}</button>)}
          </div>
          <label className="o-search"><Icon name="Search" size={16} /><input value={q} onChange={e => setQ(e.target.value)} placeholder="Search dishes" aria-label="Search dishes" /></label>
          <select className="o-input" value={sort} onChange={e => setSort(e.target.value as typeof sort)} aria-label="Sort dishes">
            {SORTS.map(s => <option key={s}>{s}</option>)}
          </select>
        </div>
        {shown.length === 0 ? <div className="o-card"><Empty icon="Search" title="No dishes match">Try another word or the All menu tab.</Empty></div> : (
          <div className="o-dishes">
            {shown.map(m => {
              const inCart = lines.find(l => l.item.id === m.id)?.qty;
              const rank = popular.get(m.name);
              return (
                <button key={m.id} type="button" className={`o-dish${m.available ? "" : " off"}`} onClick={() => add(m)} aria-label={`Add ${m.name}`}>
                  <DishArt dish={m} className="art">
                    {rank !== undefined && rank < 5 && <em>Popular</em>}
                    {!m.available && <em>Off today</em>}
                    {inCart ? <strong>{inCart}</strong> : null}
                  </DishArt>
                  <div className="info"><div><span>{m.name}</span><b>{money(m.price, m.currency)}</b></div><u>Add</u></div>
                </button>
              );
            })}
          </div>
        )}
      </section>

      <aside className="o-order" aria-label="Order" ref={setPanel}>
        <h2>Order</h2>
        <p className="cap">Order details</p>
        {!tablesOnly && <div className="o-order-type">
          <button type="button" aria-pressed={type === "DineIn"} onClick={() => setType("DineIn")}>Dine in</button>
          <button type="button" aria-pressed={type === "Takeaway"} onClick={() => { setType("Takeaway"); setTableId(null); }}>Takeaway</button>
        </div>}
        {type === "DineIn" && (
          <div style={{ padding: "10px 18px 0" }}>
            <select className="o-input" value={tableId ?? ""} onChange={e => setTableId(e.target.value ? Number(e.target.value) : null)} aria-label="Table">
              <option value="">{tablesOnly ? "Choose the table" : "Pay now, no table"}</option>
              {(tables.data ?? []).filter(t => t.active).map(t => <option key={t.id} value={t.id}>Table {t.name}{t.tab ? ` · open, ${money(t.tab.total, cur)}` : " · free"}</option>)}
            </select>
            {table && <p className="sub" style={{ fontSize: 12.5, margin: "6px 0 0" }}>Goes on table {table.name}&apos;s bill{table.tab ? "" : " (opens it)"}. Guests pay when they leave.</p>}
          </div>
        )}
        <div className="o-lines">
          {lines.length === 0 ? <Empty icon="ShoppingCart" title="No dishes yet">Tap a dish to add it.</Empty> : lines.map((l, i) => (
            <div key={l.item.id} className="o-line">
              <span className="n">{i + 1}</span>
              <DishArt dish={l.item} className="thumb" />
              <div>
                <div className="name">{l.item.name}</div>
                <div className="qty">
                  <button type="button" onClick={() => change(l.item.id, -1)} aria-label={`One less ${l.item.name}`}><Icon name="Minus" size={14} /></button>
                  <span>{l.qty}</span>
                  <button type="button" onClick={() => change(l.item.id, 1)} aria-label={`One more ${l.item.name}`}><Icon name="Plus" size={14} /></button>
                </div>
              </div>
              <span className="price">{money(l.item.price * l.qty, cur)}</span>
            </div>
          ))}
        </div>
        <p className="cap">{tablesOnly ? "This round" : "Payment details"}</p>
        <div className="o-sums">
          <div><span>Items</span><span>{items}</span></div>
          <div><span>Sub total</span><span>{money(quote?.subtotal ?? 0, cur)}</span></div>
          <div><span>{taxNote}</span><span>{money(quote?.tax ?? 0, cur)}</span></div>
          <div className="total"><span>Total</span><span>{money(quote?.total ?? 0, cur)}</span></div>
        </div>
        <div className="o-order-foot">
          <button type="button" className="o-btn primary big" disabled={lines.length === 0 || (tablesOnly && !tableId)} onClick={() => setPaying(true)}>
            {tableId || tablesOnly ? "Send to kitchen" : "Proceed order"}
          </button>
          {lines.length > 0 && <button type="button" className="o-btn small" onClick={() => refreshQuote([])}>Clear order</button>}
        </div>
      </aside>

      {lines.length > 0 && !panelSeen && (
        <button type="button" className="o-cart-bar" onClick={() => panel?.scrollIntoView({ behavior: "smooth" })}>
          <span>View order · {items} item{items > 1 ? "s" : ""}</span><span>{money(quote?.total ?? 0, cur)}</span>
        </button>
      )}
      {paying && id && (
        <PaySheet outletId={id} lines={lines} type={type} table={table ?? null} total={quote?.total ?? 0} cur={cur} offers={offers.data ?? []}
          onClose={() => setPaying(false)} fail={toast.fail}
          onDone={p => { setPaying(false); setPlaced(p); refreshQuote([]); setTableId(null); tables.reload(); }} />
      )}
      {placed && id && <Done outletId={id} placed={placed} onClose={() => setPlaced(null)} fail={toast.fail} />}
      {toast.node}
    </div>
  );
}

function PaySheet({ outletId, lines, type, table, total, cur, offers, onClose, onDone, fail }: {
  outletId: number; lines: Line[]; type: string; table: Table | null; total: number; cur: string; offers: Discount[];
  onClose: () => void; onDone: (p: Placed) => void; fail: (e: unknown) => void;
}) {
  const { role, has } = useOutletScope();
  const points = has("Regulars");
  const [pay, setPay] = useState<Pay>(CASH);
  const [given, setGiven] = useState("");
  const [discountId, setDiscountId] = useState<number | null>(null);
  const [phone, setPhone] = useState("");
  const [customer, setCustomer] = useState<Customer | null | "none">(null);
  const [redeem, setRedeem] = useState(false);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState("");
  const toTable = !!table;
  const change = Number(given) - total;

  const lookup = () => {
    if (phone.trim().length < 7) return;
    call<Customer>(`/api/outlets/${outletId}/customers/lookup?phone=${encodeURIComponent(phone.trim())}`)
      .then(setCustomer).catch(e => { if (e instanceof Refused && e.status === 404) setCustomer("none"); else fail(e); });
  };

  const place = async () => {
    setBusy(true);
    try {
      let tabId: number | null = null;
      if (table) tabId = table.tab?.id ?? (await call<{ id: number }>(`/api/outlets/${outletId}/tables/${table.id}/tabs`, { method: "POST", body: JSON.stringify({ covers: 2 }) })).id;
      const c = typeof customer === "object" && customer ? customer : null;
      const placed = await call<Placed>(`/api/outlets/${outletId}/orders`, { method: "POST", body: JSON.stringify({
        type: table ? "DineIn" : type, ...(table ? { paymentMethod: "Tab" } : payBody(pay)), lines: lines.map(l => ({ menuItemId: l.item.id, quantity: l.qty })),
        clientOrderId: crypto.randomUUID(), tabId, discountId: table ? null : discountId,
        customerPhone: !table && phone.trim() ? phone.trim() : null, redeemPoints: !table && c && redeem ? c.points : 0, note: note.trim() || null,
      }) });
      onDone(placed);
    } catch (e) { fail(e); } finally { setBusy(false); }
  };

  return (
    <Sheet title={toTable ? `Send to table ${table!.name}` : "Take payment"} onClose={onClose}>
      <div className="o-sums" style={{ padding: 0 }}>
        {lines.map(l => <div key={l.item.id}><span>{l.qty} × {l.item.name}</span><span>{money(l.item.price * l.qty, cur)}</span></div>)}
        <div className="total"><span>Total{points && " before any offer"}</span><span>{money(total, cur)}</span></div>
      </div>
      <label className="o-form" style={{ margin: "10px 0" }}><span className="o-field">Note for the kitchen (optional)
        <input value={note} maxLength={180} onChange={e => setNote(e.target.value)} placeholder="Allergy, no onion, extra spicy…" /></span></label>
      {toTable ? <p className="sub">The dishes go to the kitchen now and onto the table&apos;s bill. {role === "TableManager" ? "The cashier takes the payment" : "Take payment"} when the guests ask for the bill.</p> : (
        <div className="o-form">
          <PayMethod outletId={outletId} total={total} cur={cur} value={pay} onChange={setPay} />
          <span className="hint">Payments that confirm themselves (eSewa, Khalti, Fonepay, UPI){points && " and the loyalty wallet"} are taken on the till app.</span>
          {pay.method === "Cash" && (
            <label>Cash given (optional)
              <input inputMode="decimal" value={given} onChange={e => setGiven(e.target.value)} placeholder={String(Math.ceil(total))} />
              {given && <span className="hint" style={{ color: change < 0 ? "var(--bad)" : "var(--ok)", fontWeight: 700 }}>{change < 0 ? `Short by ${money(-change, cur)}` : `Change to give: ${money(change, cur)}`}</span>}
            </label>
          )}
          <label>{points ? "Loyalty member's phone (optional)" : "Customer's phone (optional)"}
            <div style={{ display: "flex", gap: 8 }}>
              <input inputMode="tel" value={phone} onChange={e => { setPhone(e.target.value); setCustomer(null); }} onBlur={lookup} placeholder="98XXXXXXXX" />
              <button type="button" className="o-btn" onClick={lookup}>Find</button>
            </div>
            {customer === "none" && <span className="hint">New customer{points ? ": they'll start earning points with this order" : ": they'll be saved with this order"}.</span>}
            {customer && customer !== "none" && (
              <span className="hint">{points ? `${customer.name ?? "Member"} has ${customer.points} points (${money(customer.pointsValue, cur)}).` : customer.name ?? "Found"}
                {points && customer.canRedeem && <label style={{ display: "inline-flex", gap: 6, marginLeft: 8, fontWeight: 600 }}><input type="checkbox" checked={redeem} onChange={e => setRedeem(e.target.checked)} style={{ minHeight: 0, width: "auto" }} /> Use them</label>}
              </span>
            )}
          </label>
          {offers.length > 0 && (
            <label>Offer
              <select value={discountId ?? ""} onChange={e => setDiscountId(e.target.value ? Number(e.target.value) : null)}>
                <option value="">No offer</option>
                {offers.map(o => <option key={o.id} value={o.id}>{o.name}{o.kind === "Percent" ? ` (${o.value}% off)` : ` (${money(o.value, cur)} off)`}{o.minSpend ? `, over ${money(o.minSpend, cur)}` : ""}</option>)}
              </select>
            </label>
          )}
        </div>
      )}
      <button type="button" className="o-btn primary big" disabled={busy || (!toTable && !payReady(pay))} onClick={place}>{busy ? "Sending…" : toTable ? "Send to kitchen" : `${payWords(pay)}, send to kitchen`}</button>
    </Sheet>
  );
}

function Done({ outletId, placed, onClose, fail }: { outletId: number; placed: Placed; onClose: () => void; fail: (e: unknown) => void }) {
  const print = () => call<{ text: string }>(`/api/outlets/${outletId}/orders/${placed.id}/receipt`).then(r => {
    const w = window.open("", "_blank", "width=420,height=640");
    if (!w) return;
    w.document.write(`<pre style="font:13px/1.35 monospace;margin:16px">${r.text.replace(/[<&]/g, c => c === "<" ? "&lt;" : "&amp;")}</pre>`);
    w.document.close(); w.focus(); w.print();
  }).catch(fail);
  return (
    <Sheet title="Order sent to the kitchen" onClose={onClose}>
      <div className="o-empty"><i><Icon name="Check" size={28} /></i><b>Order #{placed.number}</b>
        <p>{placed.paymentMethod === "Tab" ? `On table ${placed.tableName}'s bill.` : placed.paymentMethod === "Credit" ? `${money(placed.total, placed.currency)} added to the khata.`
          : `${money(placed.total, placed.currency)} paid by ${placed.paymentMethod === "QR" ? "QR" : placed.paymentMethod.toLowerCase()}.`}
          {placed.discount > 0 && ` ${placed.discountLabel ?? "Offer"}: ${money(placed.discount, placed.currency)} off.`}</p>
      </div>
      <div className="o-head-actions" style={{ justifyContent: "center" }}>
        {placed.paymentMethod !== "Tab" && <button type="button" className="o-btn" onClick={print}><Icon name="Printer" size={16} />Print receipt</button>}
        <button type="button" className="o-btn primary" onClick={onClose}>Next order</button>
      </div>
    </Sheet>
  );
}
