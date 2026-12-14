"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Order = { id: number; number: number; type: string; status: "New" | "Preparing" | "Ready"; createdAt: string; kind: string; tableName: string | null;
  channel: string | null; online: boolean; lines: { name: string; quantity: number }[] };
type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean };
type Stock = { ingredientId: number; name: string; unit: string; quantity: number; parLevel: number; low: boolean; onOrder: number; reorderAt: number; drafted: number };
type Po = { id: number; ingredient: string; quantity: number; status: string; orderedAt: string; receivedAt: string | null; supplier: string; cost: number | null };
type Waste = { id: number; ingredient: string; unit: string; quantity: number; reason: string; note: string | null; cost: number | null; loggedBy: string; at: string; undone: boolean };
type WasteList = { currency: string; cost: number; entries: Waste[] };
type Job = { id: number; equipment: string; description: string; urgent: boolean; reportedAt: string; reportedBy: string | null; hoursDown: number; kind: string };
type Equip = { id: number; name: string; kind: string; status: string; nextServiceDue: string | null; daysToService: number | null; inWarranty: boolean; openJobId: number | null; serviceContact: string | null };
type Equipment = { items: Equip[]; open: Job[]; broken: number; serviceDue: number; spendThisMonth: number; currency: string };

const TABS = ["Live orders", "Menu", "Stock", "Waste", "Equipment"] as const;
type Tab = (typeof TABS)[number];
const COLUMNS: { status: Order["status"]; label: string; next: string; tone: string }[] = [
  { status: "New", label: "New", next: "Start cooking", tone: "warn" },
  { status: "Preparing", label: "Cooking", next: "Mark ready", tone: "info" },
  { status: "Ready", label: "Ready", next: "Served", tone: "ok" },
];
const REASONS = ["Expired", "Spoiled", "Dropped", "Overproduced", "Returned", "Other"];
const mins = (iso: string) => Math.max(0, Math.round((Date.now() - Date.parse(iso)) / 60000));
const amount = (n: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(n).toLocaleString("en-IN")}`;
const when = (iso: string) => new Date(iso).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

/** The outlet's kitchen: tickets in the order they came, what's on or off the menu, stock and deliveries, waste and equipment. */
export default function KitchenPage() {
  const scope = useOutletScope();
  const [tab, setTab] = useState<Tab>("Live orders");
  const [msg, setMsg] = useState<string | null>(null);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const id = scope.outletId;

  return (
    <div className="dash fo op">
      <div className="dash-head">
        <div>
          <h1>Kitchen</h1>
          <p className="sub">Tickets, menu, stock, waste and equipment at {scope.outlet?.name ?? "your outlet"}. Cooks use the Kitchen screen in the phone app; this is the manager&apos;s view.</p>
        </div>
        <div className="seg compact" role="tablist" aria-label="Kitchen pages">
          {TABS.map(t => <button key={t} type="button" role="tab" aria-selected={tab === t} onClick={() => { setTab(t); setMsg(null); }}>{t}</button>)}
        </div>
      </div>
      {msg && <p className="err" role="alert">{msg}</p>}
      {id && tab === "Live orders" && <Tickets outletId={id} fail={fail} />}
      {id && tab === "Menu" && <Menu outletId={id} fail={fail} />}
      {id && tab === "Stock" && <StockView outletId={id} fail={fail} />}
      {id && tab === "Waste" && <WasteView outletId={id} fail={fail} />}
      {id && tab === "Equipment" && <EquipmentView outletId={id} fail={fail} />}
    </div>
  );
}

type Props = { outletId: number; fail: (e: unknown) => void };

function Tickets({ outletId, fail }: Props) {
  const [orders, setOrders] = useState<Order[] | null>(null);
  const load = useCallback(() => { call<Order[]>(`/api/outlets/${outletId}/orders?open=true`).then(setOrders).catch(fail); }, [outletId, fail]);
  useEffect(() => { load(); const t = setInterval(load, 10_000); return () => clearInterval(t); }, [load]);
  const advance = (o: Order) => call(`/api/outlets/${outletId}/orders/${o.id}/advance`, { method: "POST" }).then(load).catch(fail);
  if (!orders) return <p className="sub">Loading…</p>;
  const sorted = [...orders].sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));

  return (
    <>
      <section className="stat-row od-live k-stats">
        {COLUMNS.map(c => <div key={c.status} className="stat"><i className={`dot ${c.status === "New" ? "yellow" : c.status === "Preparing" ? "mint" : "orange"}`}><Icon name={c.status === "New" ? "Clock" : c.status === "Preparing" ? "CookingPot" : "Utensils"} /></i><b>{orders.filter(o => o.status === c.status).length}</b><span>{c.label}</span></div>)}
        <div className="stat"><i className="dot salmon"><Icon name="TriangleAlert" /></i><b>{orders.filter(o => o.status !== "Ready" && mins(o.createdAt) >= 20).length}</b><span>Waiting 20 min+</span></div>
      </section>
      <div className="k-board">
        {COLUMNS.map(c => (
          <section key={c.status} className="panel">
            <div className="panel-head"><h2 className="fo-cap">{c.label}</h2><span className={`badge ${c.tone}`}>{sorted.filter(o => o.status === c.status).length}</span></div>
            {sorted.filter(o => o.status === c.status).length === 0 ? <p className="fo-foot">Nothing here.</p> : sorted.filter(o => o.status === c.status).map(o => {
              const m = mins(o.createdAt);
              return (
                <article key={o.id} className={`k-ticket${m >= 20 && c.status !== "Ready" ? " late" : ""}`}>
                  <header><b>#{o.number}</b><span>{o.tableName ?? (o.channel ?? (o.online ? "Website" : o.type === "DineIn" ? "Dine in" : o.type))}</span><em>{m} min</em></header>
                  <ul>{o.lines.map((l, i) => <li key={i}><b>{l.quantity}×</b> {l.name}</li>)}</ul>
                  <button type="button" className={c.status === "Ready" ? "small" : "pri small"} onClick={() => advance(o)}>{c.next}</button>
                </article>
              );
            })}
          </section>
        ))}
      </div>
      <p className="fo-foot">Refreshes every 10 seconds. Tickets over 20 minutes turn red.</p>
    </>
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
  const [stock, setStock] = useState<Stock[] | null>(null);
  const [pos, setPos] = useState<Po[]>([]);
  const load = useCallback(() => {
    call<Stock[]>(`/api/outlets/${outletId}/stock`).then(setStock).catch(fail);
    call<Po[]>(`/api/outlets/${outletId}/purchase-orders`).then(setPos).catch(fail);
  }, [outletId, fail]);
  useEffect(load, [load]);
  const order = (s: Stock) => call(`/api/outlets/${outletId}/purchase-orders`, { method: "POST", body: JSON.stringify({ ingredientId: s.ingredientId }) }).then(load).catch(fail);
  const receive = (p: Po) => call(`/api/outlets/${outletId}/purchase-orders/${p.id}/receive`, { method: "POST" }).then(load).catch(fail);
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
              <td className="num">{s.low && !s.onOrder && <button type="button" className="small" onClick={() => order(s)}>Order to par</button>}</td>
            </tr>
          ))}</tbody>
        </table></div>
        <p className="fo-foot">Stock goes down by itself as dishes sell, from each dish&apos;s recipe. Counts and par levels can be changed in the phone app&apos;s Stock screen.</p>
      </section>
      <aside className="fo-rail">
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
      </aside>
    </div>
  );
}

function WasteView({ outletId, fail }: Props) {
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
                <td className="num">{!w.undone && <button type="button" className="small" onClick={() => undo(w)}>Undo</button>}</td>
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
              <span><b>{j.equipment}</b>: {j.description} · {j.hoursDown} h down{j.reportedBy ? ` · ${j.reportedBy}` : ""} <button type="button" className="linkish" onClick={() => fix(j)}>Mark fixed</button></span></li>
          ))}</ul>
          <p className="fo-foot">To record the repair cost and who fixed it, use Equipment in the phone app.</p>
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
