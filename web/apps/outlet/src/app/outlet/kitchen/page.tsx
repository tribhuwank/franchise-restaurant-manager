"use client";
import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { beep } from "@ng/ui/beep";
import { Icon } from "@ng/ui/icon";
import { Sheet } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Order = { id: number; number: number; type: string; status: "New" | "Preparing" | "Ready"; createdAt: string; kind: string; tableName: string | null;
  channel: string | null; online: boolean; note: string | null; lines: { name: string; quantity: number }[] };
type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean };
type Stock = { ingredientId: number; name: string; unit: string; quantity: number; parLevel: number; low: boolean; onOrder: number; reorderAt: number; drafted: number; counted: boolean };
type Count = { id: number; ingredient: string; unit: string; oldQuantity: number; newQuantity: number; difference: number; reason: string; note: string | null; cost: number | null; countedBy: string; at: string; undone: boolean };
type CountList = { currency: string; missing: number; found: number; unpriced: number; entries: Count[] };
type Po = { id: number; ingredient: string; quantity: number; status: string; orderedAt: string; receivedAt: string | null; supplier: string; cost: number | null };
type Waste = { id: number; ingredient: string; unit: string; quantity: number; reason: string; note: string | null; cost: number | null; loggedBy: string; at: string; undone: boolean };
type WasteList = { currency: string; cost: number; entries: Waste[] };
type Job = { id: number; equipment: string; description: string; urgent: boolean; reportedAt: string; reportedBy: string | null; hoursDown: number; kind: string };
type Equip = { id: number; name: string; kind: string; status: string; nextServiceDue: string | null; daysToService: number | null; inWarranty: boolean; openJobId: number | null; serviceContact: string | null };
type Equipment = { items: Equip[]; open: Job[]; broken: number; serviceDue: number; spendThisMonth: number; currency: string };

const TABS = ["Live kitchen display", "Prep & insights", "Stations & staff", "Stock & orders", "Waste", "Equipment", "Menu on/off"] as const;
type Tab = (typeof TABS)[number];
const REASONS = ["Expired", "Spoiled", "Dropped", "Overproduced", "Returned", "Other"];
const COUNT_REASONS: Record<string, string> = { Opening: "First count", Routine: "Regular count", Delivery: "Delivery not entered", Missing: "Stolen or missing", Other: "Other" };
const exact = (n: number) => +n.toFixed(3);
const amount = (n: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(n).toLocaleString("en-IN")}`;
const when = (iso: string) => new Date(iso).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

/** The outlet's kitchen: tickets in the order they came, what's on or off the menu, stock and deliveries, waste and equipment. */
export default function KitchenPage() {
  const scope = useOutletScope();
  const [tab, setTab] = useState<Tab>("Live kitchen display");
  const [msg, setMsg] = useState<string | null>(null);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const id = scope.outletId, stock = scope.has("Stock"), staff = scope.has("Staff");
  // Cooks don't see sales or who is on shift, which the stations page needs.
  const shows = (t: Tab) => t === "Stations & staff" ? scope.manager : t === "Stock & orders" || t === "Waste" ? stock : t === "Equipment" ? staff : true;

  return (
    <div className="dash fo op">
      <div className="dash-head">
        <div>
          <h1>Smart kitchen</h1>
          <p className="sub">Live tickets with timers{stock ? ", stock and waste" : ""}{staff ? ", equipment" : ""} and what to prep at {scope.outlet?.name ?? "your outlet"}.{scope.manager && " Put this page on a kitchen screen; cooks land here when they sign in."}</p>
        </div>
        <div className="seg compact" role="tablist" aria-label="Kitchen pages">
          {TABS.filter(shows).map(t => <button key={t} type="button" role="tab" aria-selected={tab === t} onClick={() => { setTab(t); setMsg(null); }}>{t === "Stations & staff" && !staff ? "Stations" : t}</button>)}
        </div>
      </div>
      {msg && <p className="err" role="alert">{msg}</p>}
      {id && tab === "Live kitchen display" && <Tickets outletId={id} fail={fail} />}
      {id && tab === "Prep & insights" && (scope.manager ? <PrepInsights outletId={id} fail={fail} /> : <CookPrep outletId={id} fail={fail} />)}
      {id && tab === "Stations & staff" && <Stations outletId={id} fail={fail} />}
      {id && tab === "Menu on/off" && <Menu outletId={id} fail={fail} />}
      {id && tab === "Stock & orders" && <StockView outletId={id} fail={fail} />}
      {id && tab === "Waste" && <WasteView outletId={id} fail={fail} />}
      {id && tab === "Equipment" && <EquipmentView outletId={id} fail={fail} />}
    </div>
  );
}

type Props = { outletId: number; fail: (e: unknown) => void };

const LANES: { status: Order["status"]; label: string; dot: string; next: string; btn: string }[] = [
  { status: "New", label: "Queued / new", dot: "#38bdf8", next: "Start prep", btn: "kds-start" },
  { status: "Preparing", label: "In preparation", dot: "#eab308", next: "Mark ready", btn: "kds-ready" },
  { status: "Ready", label: "Ready / pass", dot: "#22c55e", next: "Bump / served", btn: "kds-ready" },
];
const FILTERS = ["All", "Dine in", "Takeaway", "Delivery", "Late"] as const;
const secs = (iso: string) => Math.max(0, Math.floor((Date.now() - Date.parse(iso)) / 1000));
const clock = (s: number) => `${String(Math.floor(s / 60)).padStart(2, "0")}m ${String(s % 60).padStart(2, "0")}s`;
const timerTone = (s: number) => s < 8 * 60 ? "g" : s < 14 * 60 ? "a" : "r";
const where = (o: Order) => o.tableName ? `Table ${o.tableName}` : o.channel ? o.channel : o.online ? "Website" : o.type === "Delivery" ? "Delivery" : o.type === "DineIn" ? "Dine in" : "Takeaway";
const kind = (o: Order) => o.tableName || o.type === "DineIn" ? "Dine in" : o.type === "Delivery" || o.channel || o.online ? "Delivery" : "Takeaway";

/** The kitchen display: tickets from the till, tables, website and delivery apps, oldest first, with live timers that turn amber then red. */
function Tickets({ outletId, fail }: Props) {
  const stock = useOutletScope().has("Stock");
  const [orders, setOrders] = useState<Order[] | null>(null);
  const [filter, setFilter] = useState<(typeof FILTERS)[number]>("All");
  const [sound, setSound] = useState(true);
  const [, tick] = useState(0);
  const [fresh, setFresh] = useState<string | null>(null);
  const [low, setLow] = useState<number | null>(null);
  const [served, setServed] = useState<Order | null>(null);
  const seen = useRef<Set<number> | null>(null);
  const soundOn = useRef(sound);
  useEffect(() => { soundOn.current = sound; }, [sound]);
  const load = useCallback(() => {
    call<Order[]>(`/api/outlets/${outletId}/orders?open=true`).then(list => {
      const before = seen.current;
      const added = before ? list.filter(o => !before.has(o.id)) : [];
      seen.current = new Set(list.map(o => o.id));
      if (added.length) { setFresh(`New order #${added[0].number} from ${where(added[0])}`); if (soundOn.current) beep(); setTimeout(() => setFresh(null), 5000); }
      setOrders(list);
    }).catch(fail);
  }, [outletId, fail]);
  useEffect(() => { if (!served) return; const t = setTimeout(() => setServed(null), 20_000); return () => clearTimeout(t); }, [served]);
  useEffect(() => { load(); const t = setInterval(load, 8_000); const c = setInterval(() => tick(x => x + 1), 1000); return () => { clearInterval(t); clearInterval(c); }; }, [load]);
  useEffect(() => { if (stock) call<Stock[]>(`/api/outlets/${outletId}/stock`).then(s => setLow(s.filter(x => x.low).length)).catch(() => {}); }, [outletId, stock]);
  // "from" is what this screen showed, so a double tap or a second screen never skips a step.
  const advance = (o: Order) => call(`/api/outlets/${outletId}/orders/${o.id}/advance?from=${o.status}`, { method: "POST" })
    .then(() => { if (o.status === "Ready") setServed(o); load(); }).catch(fail);
  const back = (o: Order, from: string) => call(`/api/outlets/${outletId}/orders/${o.id}/back?from=${from}`, { method: "POST" })
    .then(() => { setServed(null); load(); }).catch(fail);
  if (!orders) return <p className="sub">Loading…</p>;
  const active = orders.filter(o => o.status !== "Ready");
  const avg = active.length ? Math.round(active.reduce((s, o) => s + secs(o.createdAt), 0) / active.length) : 0;
  const late = orders.filter(o => o.status !== "Ready" && secs(o.createdAt) >= 14 * 60);
  const shown = [...orders].filter(o => filter === "All" || (filter === "Late" ? late.includes(o) : kind(o) === filter))
    .sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));
  const count = (f: (typeof FILTERS)[number]) => f === "All" ? orders.length : f === "Late" ? late.length : orders.filter(o => kind(o) === f).length;

  return (
    <div className="kds">
      <div className="kds-top">
        <div className="kds-stat"><span>Avg ticket</span><b className={`t-${timerTone(avg)}`}>{clock(avg)}</b></div>
        <div className="kds-stat"><span>Active orders</span><b>{active.length} <small>({late.length} late)</small></b></div>
        {stock && <div className="kds-stat"><span>Stock alerts</span><b className={low ? "t-r" : ""}>{low ?? "–"} <small>low</small></b></div>}
        <div className="kds-clock"><b>{new Date().toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit", second: "2-digit" })}</b><span>{new Date().toLocaleDateString("en-IN", { weekday: "short", day: "numeric", month: "short" })}</span></div>
        <button type="button" className={`kds-sound${sound ? " on" : ""}`} onClick={() => setSound(!sound)} aria-pressed={sound} aria-label={sound ? "Sound on" : "Sound off"}><Icon name="Bell" size={18} /></button>
      </div>
      <div className="kds-filter">
        <span>Filter:</span>
        {FILTERS.map(f => <button key={f} type="button" aria-pressed={filter === f} className={f === "Late" ? "late" : undefined} onClick={() => setFilter(f)}>{f} ({count(f)})</button>)}
        {/* Up here, so it never lies over another ticket's button. */}
        {served && <button type="button" className="undo" aria-live="polite" onClick={() => back(served, "Served")}>↩ Undo #{served.number} served</button>}
        <em><i className="g" /> &lt; 8m <i className="a" /> 8–14m <i className="r" /> &gt; 14m</em>
      </div>
      <div className="kds-lanes">
        {LANES.map(l => {
          const list = shown.filter(o => o.status === l.status);
          return (
            <section key={l.status} className="kds-lane">
              <header><i style={{ background: l.dot }} />{l.label}<b>{list.length}</b></header>
              {list.length === 0 ? <p className="kds-none">Nothing here</p> : list.map(o => {
                const s = secs(o.createdAt);
                const rush = s >= 14 * 60 && o.status !== "Ready";
                return (
                  <article key={o.id} className={`kds-ticket${rush ? " rush" : ""}`}>
                    <div className="kds-head"><b>#{o.number}</b><span className="kds-tag">{where(o)}</span>{rush && <span className="kds-rush">Late</span>}<em className={`t-${timerTone(s)}`}>{clock(s)}</em></div>
                    <ul>{o.lines.map((x, i) => <li key={i}><span className="kds-qty">{x.quantity}x</span><b>{x.name}</b></li>)}</ul>
                    {o.note && <p className={`kds-note${/allerg/i.test(o.note) ? " alg" : ""}`}>{/allerg/i.test(o.note) ? "⚠ " : ""}{o.note}</p>}
                    <div className="kds-actions">
                      {o.status !== "New" && <button type="button" className="kds-back" onClick={() => back(o, o.status)} aria-label={`Order #${o.number}: go back one step`}>↩ Back</button>}
                      <button type="button" className={l.btn} onClick={() => advance(o)}>{l.status === "Preparing" ? "✓ " : ""}{l.next}</button>
                    </div>
                  </article>
                );
              })}
            </section>
          );
        })}
      </div>
      {fresh && <div className="kds-toast"><Icon name="Bell" size={16} />{fresh}</div>}
    </div>
  );
}

function Menu({ outletId, fail }: Props) {
  const [items, setItems] = useState<MenuItem[] | null>(null);
  const load = useCallback(() => { call<MenuItem[]>(`/api/outlets/${outletId}/menu`).then(setItems).catch(fail); }, [outletId, fail]);
  useEffect(load, [load]);
  const toggle = (i: MenuItem) => call(`/api/outlets/${outletId}/menu/${i.id}/availability`, { method: "PUT", body: JSON.stringify({ available: !i.available }) }).then(load).catch(fail);
  if (!items) return <p className="sub">Loading…</p>;
  const cats = [...new Set(items.map(i => i.category))];
  const off = items.filter(i => !i.available).length;
  return (
    <>
      <p className="notice">{off ? `${off} dish${off === 1 ? " is" : "es are"} off the menu right now.` : "Everything on the menu can be ordered."} Turn a dish off when you run out; the till and the website stop selling it at once.</p>
      <div className="k-menu">
        {cats.map(cat => (
          <section key={cat} className="panel">
            <h2 className="fo-cap">{cat}</h2>
            <table className="plain fo-table"><tbody>{items.filter(i => i.category === cat).map(i => (
              <tr key={i.id}><td><b className={i.available ? undefined : "muted"}>{i.name}</b><small>{amount(i.price, i.currency)}</small></td>
                <td className="num"><button type="button" className={i.available ? "small" : "pri small"} onClick={() => toggle(i)}>{i.available ? "Turn off" : "Turn on"}</button></td></tr>
            ))}</tbody></table>
          </section>
        ))}
      </div>
    </>
  );
}

function StockView({ outletId, fail }: Props) {
  const { manager } = useOutletScope(); // only the manager orders and receives
  const [stock, setStock] = useState<Stock[] | null>(null);
  const [pos, setPos] = useState<Po[]>([]);
  const [counts, setCounts] = useState<CountList | null>(null);
  const [counting, setCounting] = useState<Stock | null>(null);
  const load = useCallback(() => {
    call<Stock[]>(`/api/outlets/${outletId}/stock`).then(setStock).catch(fail);
    if (!manager) return;
    call<Po[]>(`/api/outlets/${outletId}/purchase-orders`).then(setPos).catch(fail);
    call<CountList>(`/api/outlets/${outletId}/stock-counts`).then(setCounts).catch(fail);
  }, [outletId, manager, fail]);
  useEffect(load, [load]);
  const order = (s: Stock) => call(`/api/outlets/${outletId}/purchase-orders`, { method: "POST", body: JSON.stringify({ ingredientId: s.ingredientId }) }).then(load).catch(fail);
  const receive = (p: Po) => call(`/api/outlets/${outletId}/purchase-orders/${p.id}/receive`, { method: "POST" }).then(load).catch(fail);
  const undoCount = (c: Count) => call(`/api/outlets/${outletId}/stock-counts/${c.id}/undo`, { method: "POST" }).then(load).catch(fail);
  if (!stock) return <p className="sub">Loading…</p>;
  const open = pos.filter(p => p.status === "Ordered");
  const rows = [...stock].sort((a, b) => Number(b.low) - Number(a.low) || a.name.localeCompare(b.name));

  return (
    <div className="fo-grid">
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Stock</h2><span className="fo-note"><b className={stock.some(s => s.low) ? "down" : ""}>{stock.filter(s => s.low).length}</b> low of {stock.length}</span></div>
        <div className="table-wrap"><table className="plain fo-table">
          <thead><tr><th>Item</th><th className="num">In stock</th><th className="num">Par</th><th className="num">On order</th><th /></tr></thead>
          <tbody>{rows.map(s => (
            <tr key={s.ingredientId}>
              <td><b>{s.name}</b>{s.low && <small className="down">Low: reorder at {s.reorderAt} {s.unit}</small>}</td>
              <td className={`num ${s.quantity <= 0 ? "down" : s.low ? "warn-text" : ""}`}>{s.quantity} {s.unit}</td>
              <td className="num muted">{s.parLevel}</td>
              <td className="num">{s.onOrder ? `${s.onOrder} ${s.unit}` : "—"}</td>
              <td className="num">{manager && <div style={{ display: "flex", flexWrap: "wrap", gap: 8, justifyContent: "flex-end" }}>
                {s.low && !s.onOrder && <button type="button" className="small" onClick={() => order(s)}>Order to par</button>}
                <button type="button" className="small" onClick={() => setCounting(s)} aria-label={`Correct the count of ${s.name}`}>Count</button></div>}</td>
            </tr>
          ))}</tbody>
        </table></div>
        <p className="fo-foot">Stock goes down by itself as dishes sell, from each dish&apos;s recipe.{manager && <> If the shelf says something else, press Count and enter what is there. Par levels are set in the phone app&apos;s Stock screen.</>}</p>
      </section>
      {manager && <aside className="fo-rail">
        <section className="panel">
          <div className="panel-head"><h2 className="fo-cap">Deliveries due</h2><span className="fo-note">{open.length}</span></div>
          {open.length === 0 ? <p className="fo-foot">Nothing on order.</p> : (
            <ul className="od-list">{open.map(p => (
              <li key={p.id}><b>{p.quantity} × {p.ingredient}</b><small>{p.supplier} · ordered {when(p.orderedAt)}</small>
                <button type="button" className="small" onClick={() => receive(p)}>Received</button></li>
            ))}</ul>
          )}
          <p className="fo-foot">Mark a delivery received when it arrives: it adds to stock and to your accounts.</p>
        </section>
        <section className="panel">
          <div className="panel-head"><h2 className="fo-cap">Stock counts</h2><span className="fo-note">Last 30 days</span></div>
          {counts && counts.entries.length > 0 && <p style={{ margin: "0 0 8px" }}>Missing <b className={counts.missing ? "down" : ""}>{amount(counts.missing, counts.currency)}</b> · Found <b>{amount(counts.found, counts.currency)}</b>
            {counts.unpriced > 0 && <small className="muted"> · {counts.unpriced} without a supplier price</small>}</p>}
          {!counts || counts.entries.length === 0 ? <p className="fo-foot">No counts yet. Count each item when you start, then every week.</p> : (
            <ul className="od-list">{counts.entries.slice(0, 30).map(c => (
              <li key={c.id} className={c.undone ? "muted" : undefined}><b>{c.ingredient}: {exact(c.oldQuantity)} → {exact(c.newQuantity)} {c.unit}</b>
                <small>{COUNT_REASONS[c.reason] ?? c.reason}{c.note ? `: ${c.note}` : ""}{c.cost ? ` · ${c.cost < 0 ? "−" : "+"}${amount(Math.abs(c.cost), counts.currency)}` : ""}<br />{c.countedBy} · {when(c.at)}{c.undone ? " · Undone" : ""}</small>
                {!c.undone && <button type="button" className="small" onClick={() => undoCount(c)} aria-label={`Undo the count of ${c.ingredient}`}>Undo</button>}</li>
            ))}</ul>
          )}
          <p className="fo-foot">Missing stock counts as a cost in Prime cost. It never changes your sales.</p>
        </section>
      </aside>}
      {counting && <CountSheet item={counting} outletId={outletId} onClose={() => setCounting(null)} onSaved={() => { setCounting(null); load(); }} />}
    </div>
  );
}

/** Corrects one item to what is really on the shelf. The old count, the reason and the name are kept. */
function CountSheet({ item, outletId, onClose, onSaved }: { item: Stock; outletId: number; onClose: () => void; onSaved: () => void }) {
  const [counted, setCounted] = useState("");
  const [reason, setReason] = useState(!item.counted && item.quantity === 0 ? "Opening" : "Routine");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const diff = counted === "" ? 0 : exact(Number(counted) - item.quantity);
  const setup = reason === "Opening" || reason === "Delivery";
  async function save(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError(null);
    try { await call(`/api/outlets/${outletId}/stock/${item.ingredientId}/count`, { method: "POST", body: JSON.stringify({ quantity: +counted, reason, note: note || null }) }); onSaved(); }
    catch (err) { setError(err instanceof Error ? err.message : String(err)); setBusy(false); }
  }
  return (
    <Sheet title={`Count ${item.name}`} onClose={onClose}>
      <form className="o-form" onSubmit={save}>
        <p style={{ margin: 0 }}>The app expects <b>{exact(item.quantity)} {item.unit}</b>.</p>
        <label>You counted ({item.unit})<input type="number" inputMode="decimal" min={0} max={100000} step="any" value={counted} onChange={e => setCounted(e.target.value)} required autoFocus /></label>
        <div className="o-field"><span>Why it changed</span>
          <div className="o-choice">{Object.entries(COUNT_REASONS).filter(([k]) => k !== "Opening" || !item.counted).map(([k, label]) =>
            <button key={k} type="button" aria-pressed={reason === k} onClick={() => setReason(k)}>{label}</button>)}</div></div>
        <label>{reason === "Other" ? "What happened?" : "Note (optional)"}<input value={note} onChange={e => setNote(e.target.value)} maxLength={200} required={reason === "Other"} /></label>
        {diff !== 0 && <p className="notice" style={{ margin: 0 }}>{Math.abs(diff)} {item.unit} {diff < 0 ? "less" : "more"} than expected. {diff < 0 ? "It will show as missing stock, not as sales."
          : setup ? "It is added to stock and not counted as found." : "It will show as found stock."}</p>}
        {error && <p className="err" role="alert">{error}</p>}
        <button type="submit" className="pri" disabled={busy}>{busy ? "Saving…" : "Save count"}</button>
      </form>
    </Sheet>
  );
}

function WasteView({ outletId, fail }: Props) {
  const { manager } = useOutletScope();
  const [list, setList] = useState<WasteList | null>(null);
  const [stock, setStock] = useState<Stock[]>([]);
  const [add, setAdd] = useState({ ingredientId: "", quantity: "", reason: "Spoiled", note: "" });
  const load = useCallback(() => {
    call<WasteList>(`/api/outlets/${outletId}/waste`).then(setList).catch(fail);
    call<Stock[]>(`/api/outlets/${outletId}/stock`).then(setStock).catch(fail);
  }, [outletId, fail]);
  useEffect(load, [load]);
  async function log(e: FormEvent) {
    e.preventDefault();
    try {
      await call(`/api/outlets/${outletId}/waste`, { method: "POST", body: JSON.stringify({ ingredientId: +add.ingredientId, quantity: +add.quantity, reason: add.reason, note: add.note || null }) });
      setAdd({ ingredientId: "", quantity: "", reason: "Spoiled", note: "" }); load();
    } catch (err) { fail(err); }
  }
  const undo = (w: Waste) => call(`/api/outlets/${outletId}/waste/${w.id}/undo`, { method: "POST" }).then(load).catch(fail);
  if (!list) return <p className="sub">Loading…</p>;
  const unit = stock.find(s => String(s.ingredientId) === add.ingredientId)?.unit;

  return (
    <div className="fo-grid">
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Thrown away</h2><span className="fo-note">Cost <b className={list.cost ? "down" : ""}>{amount(list.cost, list.currency)}</b></span></div>
        {list.entries.length === 0 ? <p className="empty">No waste logged in this period.</p> : (
          <div className="table-wrap"><table className="plain fo-table">
            <thead><tr><th>Item</th><th>Why</th><th className="num">Cost</th><th>When</th><th /></tr></thead>
            <tbody>{list.entries.map(w => (
              <tr key={w.id} className={w.undone ? "muted" : undefined}>
                <td><b>{w.quantity} {w.unit} {w.ingredient}</b>{w.note && <small>{w.note}</small>}</td>
                <td>{w.reason}{w.undone && <small>Undone</small>}</td>
                <td className="num">{w.cost !== null ? amount(w.cost, list.currency) : "—"}</td>
                <td className="nowrap">{when(w.at)}<small>{w.loggedBy}</small></td>
                <td className="num">{manager && !w.undone && <button type="button" className="small" onClick={() => undo(w)}>Undo</button>}</td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
      </section>
      <aside className="fo-rail">
        <form className="panel op-form one" onSubmit={log}>
          <h2 className="fo-cap">Log waste</h2>
          <label className="wide">Item<select value={add.ingredientId} onChange={e => setAdd({ ...add, ingredientId: e.target.value })} required>
            <option value="">Pick…</option>{stock.map(s => <option key={s.ingredientId} value={s.ingredientId}>{s.name}</option>)}
          </select></label>
          <label>Amount{unit && ` (${unit})`}<input type="number" min={0} step="0.01" value={add.quantity} onChange={e => setAdd({ ...add, quantity: e.target.value })} required /></label>
          <label>Why<select value={add.reason} onChange={e => setAdd({ ...add, reason: e.target.value })}>{REASONS.map(r => <option key={r}>{r}</option>)}</select></label>
          <label className="wide">Note<input value={add.note} onChange={e => setAdd({ ...add, note: e.target.value })} maxLength={200} /></label>
          <div className="op-actions wide"><button type="submit" className="pri small"><Icon name="Trash2" size={16} />Log it</button></div>
          <p className="fo-foot">Takes it off stock and keeps what it cost.</p>
        </form>
      </aside>
    </div>
  );
}

function EquipmentView({ outletId, fail }: Props) {
  const { manager } = useOutletScope();
  const [eq, setEq] = useState<Equipment | null>(null);
  const [report, setReport] = useState<{ id: number; description: string; urgent: boolean } | null>(null);
  const load = useCallback(() => { call<Equipment>(`/api/outlets/${outletId}/equipment`).then(setEq).catch(fail); }, [outletId, fail]);
  useEffect(load, [load]);
  async function send(e: FormEvent) {
    e.preventDefault();
    if (!report) return;
    try { await call(`/api/outlets/${outletId}/equipment/${report.id}/report`, { method: "POST", body: JSON.stringify({ description: report.description, urgent: report.urgent }) }); setReport(null); load(); }
    catch (err) { fail(err); }
  }
  const fix = (j: Job) => call(`/api/outlets/${outletId}/equipment/jobs/${j.id}/fix`, { method: "POST", body: JSON.stringify({ note: "Fixed" }) }).then(load).catch(fail);
  if (!eq) return <p className="sub">Loading…</p>;

  return (
    <>
      <div className="fo-kpis">
        <section className="fo-kpi"><h2>Machines</h2><b>{eq.items.length}</b></section>
        <section className="fo-kpi"><h2>Broken</h2><b className={eq.broken ? "down" : ""}>{eq.broken}</b></section>
        <section className="fo-kpi"><h2>Service due</h2><b className={eq.serviceDue ? "warn-text" : ""}>{eq.serviceDue}</b></section>
        <section className="fo-kpi"><h2>Repairs this month</h2><b>{amount(eq.spendThisMonth, eq.currency)}</b></section>
      </div>
      {eq.open.length > 0 && (
        <section className="panel">
          <div className="panel-head"><h2 className="fo-cap">Open problems</h2></div>
          <ul className="fo-work">{eq.open.map(j => (
            <li key={j.id} className={j.urgent ? "bad" : "warn"}><Icon name="Wrench" size={16} />
              <span><b>{j.equipment}</b>: {j.description} · {j.hoursDown} h down{j.reportedBy ? ` · ${j.reportedBy}` : ""} {manager && <button type="button" className="linkish" onClick={() => fix(j)}>Mark fixed</button>}</span></li>
          ))}</ul>
          {manager && <p className="fo-foot">To record the repair cost and who fixed it, use Equipment in the phone app.</p>}
        </section>
      )}
      {report && (
        <form className="panel op-form" onSubmit={send}>
          <h2 className="fo-cap">Report a problem: {eq.items.find(i => i.id === report.id)?.name}</h2>
          <label className="wide">What&apos;s wrong<input value={report.description} onChange={e => setReport({ ...report, description: e.target.value })} required minLength={3} maxLength={300} /></label>
          <label className="check"><input type="checkbox" checked={report.urgent} onChange={e => setReport({ ...report, urgent: e.target.checked })} />Urgent (food safety, or the kitchen can&apos;t work)</label>
          <div className="op-actions"><button type="submit" className="pri small">Report</button><button type="button" className="small" onClick={() => setReport(null)}>Cancel</button></div>
        </form>
      )}
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Equipment</h2></div>
        {eq.items.length === 0 ? <p className="empty">No equipment listed yet. Add it from the phone app.</p> : (
          <div className="table-wrap"><table className="plain fo-table">
            <thead><tr><th>Machine</th><th>Status</th><th>Next service</th><th /></tr></thead>
            <tbody>{eq.items.map(i => (
              <tr key={i.id}>
                <td><b>{i.name}</b><small>{i.kind}{i.inWarranty ? " · in warranty" : ""}{i.serviceContact ? ` · ${i.serviceContact}` : ""}</small></td>
                <td><span className={`badge ${i.status === "Working" ? "ok" : i.status === "Broken" ? "bad" : "warn"}`}>{i.status}</span></td>
                <td className={i.daysToService !== null && i.daysToService < 0 ? "down" : ""}>{i.nextServiceDue ? new Date(i.nextServiceDue + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" }) : "—"}</td>
                <td className="num">{!i.openJobId && <button type="button" className="small" onClick={() => setReport({ id: i.id, description: "", urgent: false })}>Report problem</button>}</td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
      </section>
    </>
  );
}

type PrepLine = { menuItemId: number; name: string; quantity: number };
type Insight = { outlets: { currency: string; prepFor: string; prep: PrepLine[]; busiestTime: string | null; bestDish: string | null }[];
  lowMargin: { name: string; foodShare: number | null }[]; worst: { name: string; quantity: number }[] };
type DashK = { currency: string; live: { waiting: number; preparing: number; ready: number }; stock: { ingredient: string; unit: string; quantity: number; reorderAt: number; par: number; out: boolean }[];
  onShift: { name: string; role: string; since: string }[]; notClockedIn: { name: string; role: string; start: string }[]; equipmentFaults: number; urgentFaults: number;
  hours: { name: string; count: number; amount: number }[] };
type Card = { tone: "bad" | "warn" | "ok" | "info"; icon: string; title: string; text: string };

/** Tomorrow's prep with a tick for each dish, kept on this device for the day. */
function PrepList({ outletId, prepFor, prep }: { outletId: number; prepFor?: string; prep: PrepLine[] }) {
  const key = `prep.${outletId}.${new Date().toLocaleDateString("en-CA")}`;
  const [done, setDone] = useState<number[]>(() => { try { return JSON.parse(localStorage.getItem(key) ?? "[]"); } catch { return []; } });
  const toggle = (id: number) => { const next = done.includes(id) ? done.filter(x => x !== id) : [...done, id]; setDone(next); localStorage.setItem(key, JSON.stringify(next)); };
  return (
    <section className="o-card">
      <div className="o-card-head"><div><h2>Smart prep list</h2><p>For {prepFor ? new Date(prepFor + "T00:00:00").toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "short" }) : "tomorrow"}, from the same weekday over the last 8 weeks. Tick each one as it&apos;s done.</p></div>
        <span className="o-pill info">{done.length} / {prep.length}</span></div>
      {prep.length === 0 ? <p className="sub">Needs a few weeks of sales before it can suggest amounts.</p> : (
        <div className="o-list">{prep.map(p => (
          <label key={p.menuItemId} className="o-item" style={{ cursor: "pointer", opacity: done.includes(p.menuItemId) ? .55 : 1 }}>
            <input type="checkbox" checked={done.includes(p.menuItemId)} onChange={() => toggle(p.menuItemId)} style={{ width: 22, height: 22, accentColor: "var(--red)" }} />
            <div><b style={{ textDecoration: done.includes(p.menuItemId) ? "line-through" : undefined }}>{p.name}</b><small>Expected to sell</small></div>
            <b style={{ fontSize: 20 }}>{p.quantity}</b>
          </label>
        ))}</div>
      )}
    </section>
  );
}

/** The cook's prep page: what to make for tomorrow and what is running out now. No sales figures. */
function CookPrep({ outletId, fail }: Props) {
  const [plan, setPlan] = useState<{ prepFor: string; busiestTime: string | null; prep: PrepLine[] } | null>(null);
  const [stock, setStock] = useState<Stock[]>([]);
  const counted = useOutletScope().has("Stock");
  useEffect(() => {
    call<typeof plan>(`/api/outlets/${outletId}/prep`).then(setPlan).catch(fail);
    if (counted) call<Stock[]>(`/api/outlets/${outletId}/stock`).then(setStock).catch(fail);
  }, [outletId, counted, fail]);
  if (!plan) return <p className="sub">Working it out…</p>;
  const low = stock.filter(s => s.low);
  return (
    <div className="o-grid two">
      <PrepList outletId={outletId} prepFor={plan.prepFor} prep={plan.prep} />
      {counted && <section className="o-card">
        <div className="o-card-head"><div><h2>Running low</h2><p>{plan.busiestTime ? `Busiest time: ${plan.busiestTime}. Have prep finished half an hour before.` : "Tell your manager what to order."}</p></div></div>
        {low.length === 0 ? <p className="sub">Nothing is running low.</p> : (
          <div className="o-list">{low.map(s => (
            <div key={s.ingredientId} className={`o-item${s.quantity <= 0 ? " urgent" : ""}`}>
              <div><b>{s.name}</b><small>{s.onOrder ? `${s.onOrder} ${s.unit} on order` : "Not ordered yet"}</small></div>
              <b className={s.quantity <= 0 ? "down" : "warn-text"}>{s.quantity <= 0 ? "Out" : `${s.quantity} ${s.unit}`}</b>
            </div>
          ))}</div>
        )}
      </section>}
    </div>
  );
}

/** What to prep for tomorrow from the last 8 weeks of sales, low stock to top up now, and plain-language tips worked out from the kitchen's own numbers. */
function PrepInsights({ outletId, fail }: Props) {
  const [ins, setIns] = useState<Insight | null>(null);
  const [dash, setDash] = useState<DashK | null>(null);
  const [orders, setOrders] = useState<Order[]>([]);
  const [waste, setWaste] = useState<WasteList | null>(null);
  const stock = useOutletScope().has("Stock");
  useEffect(() => {
    call<Insight>(`/api/insights?outletId=${outletId}&days=28`).then(setIns).catch(fail);
    call<DashK>(`/api/outlets/${outletId}/dashboard?period=Week`).then(setDash).catch(fail);
    call<Order[]>(`/api/outlets/${outletId}/orders?open=true`).then(setOrders).catch(fail);
    if (stock) call<WasteList>(`/api/outlets/${outletId}/waste`).then(setWaste).catch(() => {});
  }, [outletId, stock, fail]);
  if (!ins || !dash) return <p className="sub">Working it out…</p>;
  const o = ins.outlets[0];
  const cur = dash.currency;
  const late = orders.filter(x => x.status !== "Ready" && mins2(x.createdAt) >= 15);
  const counts = new Map<string, number>();
  orders.filter(x => x.status !== "Ready").forEach(x => x.lines.forEach(l => counts.set(l.name, (counts.get(l.name) ?? 0) + l.quantity)));
  const hot = [...counts.entries()].sort((a, b) => b[1] - a[1])[0];
  const out = dash.stock.filter(s => s.out);
  const low = dash.stock.filter(s => !s.out);
  const cards: Card[] = [];
  if (late.length) cards.push({ tone: "bad", icon: "TriangleAlert", title: `${late.length} ticket${late.length > 1 ? "s" : ""} waiting 15 min or more`, text: `Oldest: #${late[0].number} (${late[0].tableName ? `table ${late[0].tableName}` : late[0].type}). Bump it next or tell the guest how long.` });
  if (hot && hot[1] >= 4) cards.push({ tone: "warn", icon: "TrendingUp", title: `${hot[0]} is flying: ${hot[1]} on the board`, text: "Batch them together and put a second cook on that station." });
  if (out.length) cards.push({ tone: "bad", icon: "Package", title: `Out of ${out.map(s => s.ingredient).join(", ")}`, text: "Switch off the dishes that need it under Menu on/off, and order more under Stock & orders." });
  if (low.length) cards.push({ tone: "warn", icon: "Package", title: `${low.length} item${low.length > 1 ? "s" : ""} running low`, text: low.slice(0, 4).map(s => `${s.ingredient} ${s.quantity} ${s.unit}`).join(", ") + ". Order before tonight's rush." });
  if (dash.urgentFaults || dash.equipmentFaults) cards.push({ tone: dash.urgentFaults ? "bad" : "warn", icon: "Wrench", title: `${dash.equipmentFaults} piece${dash.equipmentFaults > 1 ? "s" : ""} of equipment reported broken`, text: "Check the Equipment tab and chase the repair." });
  if (waste && waste.cost > 0) cards.push({ tone: "info", icon: "Trash2", title: `Waste this month: ${amount(waste.cost, cur)}`, text: `Most from ${topWaste(waste)}. Prep smaller batches of it, or run it as a special before it turns.` });
  if (ins.lowMargin.length) cards.push({ tone: "info", icon: "Calculator", title: `${ins.lowMargin[0].name} costs too much to make`, text: `Food cost is ${Math.round((ins.lowMargin[0].foodShare ?? 0) * 100)}% of its price. Keep portions to the recipe; head office may reprice it.` });
  if (o?.busiestTime) cards.push({ tone: "ok", icon: "Clock", title: `Busiest time: ${o.busiestTime}`, text: "Have prep finished and the line fully staffed half an hour before." });
  if (cards.length === 0) cards.push({ tone: "ok", icon: "Check", title: "All calm", text: "No late tickets. Good time to prep ahead." });

  return (
    <div className="o-grid two">
      <PrepList outletId={outletId} prepFor={o?.prepFor} prep={o?.prep ?? []} />
      <section className="o-card">
        <div className="o-card-head"><div><h2>Kitchen tips</h2><p>Worked out from your live tickets{stock && ", stock, waste"} and sales. Nothing leaves the app.</p></div></div>
        <div className="o-list">{cards.map(c => (
          <div key={c.title} className={`o-item${c.tone === "bad" ? " urgent" : ""}`}>
            <span className="o-avatar" style={{ background: c.tone === "ok" ? "var(--p-mint)" : c.tone === "info" ? "var(--p-blue)" : "var(--tint)", color: c.tone === "ok" ? "var(--ok)" : c.tone === "bad" ? "var(--bad)" : "var(--deep)" }}><Icon name={c.icon} size={18} /></span>
            <div><b>{c.title}</b><small>{c.text}</small></div>
          </div>
        ))}</div>
      </section>
    </div>
  );
}

const mins2 = (iso: string) => Math.max(0, Math.round((Date.now() - Date.parse(iso)) / 60000));
function topWaste(w: WasteList) {
  const by = new Map<string, number>();
  w.entries.filter(e => !e.undone).forEach(e => by.set(e.ingredient, (by.get(e.ingredient) ?? 0) + (e.cost ?? 0)));
  return [...by.entries()].sort((a, b) => b[1] - a[1])[0]?.[0] ?? "a few items";
}

/** How busy each part of the menu is right now, and who is on the line. */
function Stations({ outletId, fail }: Props) {
  const [orders, setOrders] = useState<Order[] | null>(null);
  const [menu, setMenu] = useState<MenuItem[]>([]);
  const [dash, setDash] = useState<DashK | null>(null);
  const load = useCallback(() => {
    call<Order[]>(`/api/outlets/${outletId}/orders?open=true`).then(setOrders).catch(fail);
    call<DashK>(`/api/outlets/${outletId}/dashboard?period=Week`).then(setDash).catch(fail);
  }, [outletId, fail]);
  useEffect(() => { load(); call<MenuItem[]>(`/api/outlets/${outletId}/menu`).then(setMenu).catch(fail); const t = setInterval(load, 15_000); return () => clearInterval(t); }, [load, outletId, fail]);
  const staff = useOutletScope().has("Staff");
  if (!orders || !dash) return <p className="sub">Loading…</p>;
  const cat = new Map(menu.map(m => [m.name, m.category]));
  const load2 = new Map<string, { plates: number; tickets: Set<number> }>();
  orders.filter(o => o.status !== "Ready").forEach(o => o.lines.forEach(l => {
    const c = cat.get(l.name) ?? "Other";
    const x = load2.get(c) ?? { plates: 0, tickets: new Set<number>() };
    x.plates += l.quantity; x.tickets.add(o.id); load2.set(c, x);
  }));
  const cooks = Math.max(1, dash.onShift.filter(s => /cook|chef|kitchen/i.test(s.role)).length);
  const cap = 6 * cooks; // a station is busy at about 6 plates a cook on the board at once
  const rows = [...new Set([...menu.map(m => m.category)])].map(c => ({ name: c, plates: load2.get(c)?.plates ?? 0, tickets: load2.get(c)?.tickets.size ?? 0 }))
    .sort((a, b) => b.plates - a.plates);
  return (
    <div className="o-grid split">
      <section className="o-card">
        <div className="o-card-head"><div><h2>Station load</h2><p>Plates on the board by menu section. Green under 60%, amber to 85%, red above.</p></div></div>
        <div className="o-list">{rows.map(r => {
          const pct = Math.min(100, Math.round(100 * r.plates / cap));
          const tone = pct > 85 ? "#ef4444" : pct >= 60 ? "#f59e0b" : "#22c55e";
          return (
            <div key={r.name} className="o-item" style={{ display: "grid", gridTemplateColumns: "1fr auto", gap: 6 }}>
              <div><b>{r.name}</b><small>{r.plates} plates on {r.tickets} tickets</small></div><b style={{ color: tone }}>{pct}%</b>
              <div className="o-progress" style={{ gridColumn: "1 / -1" }}><em style={{ width: `${pct}%`, background: tone }} /></div>
            </div>
          );
        })}</div>
      </section>
      {staff && <section className="o-card">
        <div className="o-card-head"><h2>On the line now</h2></div>
        {dash.onShift.length === 0 ? <p className="sub">Nobody has clocked in yet.</p> : (
          <div className="o-list">{dash.onShift.map(s => (
            <div key={s.name} className="o-item"><span className="o-avatar">{s.name.split(" ").map(w => w[0]).slice(0, 2).join("")}</span>
              <div><b>{s.name}</b><small>{s.role} · since {new Date(s.since).toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit" })}</small></div></div>
          ))}</div>
        )}
        {dash.notClockedIn.length > 0 && <p className="sub" style={{ marginTop: 10 }}>Rota&apos;d but not in yet: {dash.notClockedIn.map(s => `${s.name} (${s.start.slice(0, 5)})`).join(", ")}</p>}
      </section>}
    </div>
  );
}
