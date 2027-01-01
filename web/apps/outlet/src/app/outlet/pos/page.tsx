"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useRef, useState } from "react";
import { API_URL, call, upload } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money, money2, PageHead, Pill, Sheet, Tabs, time, Toggle, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { InvoicePart } from "@ng/ui/invoice";
import { RefundsDue } from "./refunds-due";

type Bill = { id: number; number: number; at: string; kind: string; type: string; status: string; method: string; table: string | null; channel: string | null;
  subtotal: number; discount: number; discountLabel: string | null; tax: number; total: number; refunded: number; items: number; online: boolean };
type Day = { date: string; currency: string; bills: number; sales: number; discounts: number; tax: number; refunds: number; voids: number; voidAmount: number;
  waiting: number; methods: { method: string; count: number; amount: number }[]; list: Bill[] };
type Move = { id: number; in: boolean; amount: number; reason: string; by: string; at: string };
type Till = { id: number; currency: string; openedAt: string; openedBy: string; openingFloat: number; cashSales: number; cashRefunds: number; paidIn: number; paidOut: number; cashKhata: number; cashHotel: number; cashDelivery: number; cashPrepaid: number;
  expectedCash: number; closedAt: string | null; closedBy: string | null; countedCash: number | null; difference: number | null; note: string | null; movements: Move[] };
type TillState = { open: Till | null; recent: Till[] };
type Settings = { onlineOrdering: boolean; orderHours: string | null; qrOrdering: boolean; bookings: boolean; autoAssign: boolean; hasKitchenScreen: boolean };
type Refunds = { paid: number; refunded: number; left: number; currency: string; refunds: { id: number; amount: number; method: string; status: string; reason: string; instruction: string; createdAt: string; needsConfirm: boolean }[] };
type Receipt = { text: string };

const TABS = ["Today's bills", "Cash drawer", "Settings"] as const;
const today = () => new Date().toLocaleDateString("en-CA");
const STATUS: Record<string, { tone: "ok" | "warn" | "bad" | "info" | "mute"; label: string }> = {
  New: { tone: "warn", label: "New" }, Preparing: { tone: "warn", label: "Preparing" }, Ready: { tone: "info", label: "Ready" },
  Served: { tone: "ok", label: "Served" }, Cancelled: { tone: "bad", label: "Voided" }, AwaitingPayment: { tone: "mute", label: "Not paid yet" },
};

/** The manager's side of the point of sale: every bill of the day, refunds and voids, the cash drawer from float to count, and the till's switches. */
export default function PosPage() {
  const scope = useOutletScope();
  const [tab, setTab] = useState<(typeof TABS)[number]>(scope.manager ? "Today's bills" : "Cash drawer");
  const toast = useToast();
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const id = scope.outletId;
  // Refunds, voids and the till's settings are the manager's; the cashier has the drawer.
  if (!scope.manager) return (
    <>
      <PageHead title="Cash drawer" sub="From the opening float to the count at closing." />
      {id && <Drawer outletId={id} toast={toast} />}
      {toast.node}
    </>
  );
  return (
    <>
      <PageHead title="Bills & cash" sub="Every bill today, refunds and voids, and the cash drawer from opening float to the count at closing.">
        <Tabs tabs={TABS} value={tab} onChange={setTab} label="Bills and cash" />
      </PageHead>
      {id && tab === "Today's bills" && <Bills outletId={id} toast={toast} />}
      {id && tab === "Cash drawer" && <Drawer outletId={id} toast={toast} />}
      {id && tab === "Settings" && <TillSettings outletId={id} toast={toast} />}
      {toast.node}
    </>
  );
}

type T = ReturnType<typeof useToast>;

function Bills({ outletId, toast }: { outletId: number; toast: T }) {
  const [date, setDate] = useState(today);
  const [filter, setFilter] = useState("All");
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<Bill | null>(null);
  const day = useLoad<Day>(`/api/outlets/${outletId}/pos/day?date=${date}`, 30_000);
  const d = day.data;
  if (!d) return day.error ? <p className="err">{day.error}</p> : <Loading what="Loading bills" />;
  const cur = d.currency;
  const list = d.list.filter(b => (filter === "All" || (filter === "Voided" ? b.status === "Cancelled" : filter === "Refunded" ? b.refunded > 0 : b.method === filter))
    && (!q || String(b.number).includes(q.trim()) || (b.table ?? "").toLowerCase().includes(q.trim().toLowerCase())));
  const methods = Array.from(new Set(d.list.map(b => b.method)));

  return (
    <>
      <RefundsDue outletId={outletId} toast={toast} onChanged={day.reload} />
      <div className="o-kpis">
        <div><span>Sales</span><b>{money(d.sales, cur)}</b><small>{d.bills} bills · tax {money(d.tax, cur)}</small></div>
        <div><span>Average bill</span><b>{money(d.bills ? d.sales / d.bills : 0, cur)}</b><small>including tax</small></div>
        <div><span>Offers given</span><b>{money(d.discounts, cur)}</b><small>off menu prices</small></div>
        <div className={d.refunds ? "bad" : ""}><span>Refunds</span><b>{money(d.refunds, cur)}</b><small>handed back today</small></div>
        <div className={d.voids ? "bad" : ""}><span>Voids</span><b>{d.voids}</b><small>{money(d.voidAmount, cur)} cancelled</small></div>
      </div>
      <div className="o-grid split">
        <section className="o-card">
          <div className="o-card-head">
            <div><h2>Bills</h2><p>Tap a bill to see it, print it or refund it. Table rounds show on the table&apos;s final bill.</p></div>
            <div className="o-head-actions">
              <input type="date" className="o-input" style={{ width: 160 }} value={date} max={today()} onChange={e => setDate(e.target.value || today())} aria-label="Day" />
              <input className="o-input" style={{ width: 140 }} value={q} onChange={e => setQ(e.target.value)} placeholder="Bill no. or table" aria-label="Find a bill" />
            </div>
          </div>
          <div className="o-choice" style={{ marginBottom: 10 }}>
            {["All", ...methods, "Refunded", "Voided"].map(f => <button key={f} type="button" className="o-btn small" aria-pressed={filter === f} onClick={() => setFilter(f)}>{f}</button>)}
          </div>
          {list.length === 0 ? <Empty icon="Receipt" title={d.list.length ? "No bills match" : "No bills yet"}>{d.list.length ? "Try another filter." : "Bills appear here as soon as the till takes an order."}</Empty> : (
            <div className="o-scroll"><table className="o-table stack">
              <thead><tr><th>Bill</th><th>Time</th><th className="hide-sm">Where</th><th>Paid by</th><th>Status</th><th className="num">Total</th></tr></thead>
              <tbody>
                {list.map(b => (
                  <tr key={b.id} className="click" onClick={() => setOpen(b)}>
                    <td><b>#{b.number}</b><small>{b.items} items</small></td>
                    <td>{time(b.at)}</td>
                    <td className="hide-sm">{b.table?.startsWith("Room ") ? b.table : b.table ? `Table ${b.table}` : b.channel ?? (b.online ? "Website" : b.type === "Delivery" ? "Delivery" : b.type === "DineIn" ? "Dine in" : "Takeaway")}</td>
                    <td>{b.method}</td>
                    <td><Pill tone={STATUS[b.status]?.tone ?? "mute"}>{STATUS[b.status]?.label ?? b.status}</Pill>{b.refunded > 0 && b.status !== "Cancelled" && <> <Pill tone="info">Refunded {money(b.refunded, cur)}</Pill></>}</td>
                    <td className="num"><b>{money2(b.total, cur)}</b>{b.discount > 0 && <small>{money(b.discount, cur)} off</small>}</td>
                  </tr>
                ))}
              </tbody>
            </table></div>
          )}
        </section>
        <section className="o-card">
          <div className="o-card-head"><h2>How guests paid</h2></div>
          {d.methods.length === 0 ? <Empty icon="Wallet" title="Nothing paid yet" /> : (
            <div className="o-list">
              {d.methods.map(m => (
                <div key={m.method} className="o-item">
                  <span className="o-avatar"><Icon name={m.method === "Room" ? "BedDouble" : m.method === "Cash" ? "Banknote" : m.method === "Card" ? "CreditCard" : m.method === "Tab" ? "Armchair" : "Wallet"} size={18} /></span>
                  <div><b>{m.method === "Tab" ? "Table bills" : m.method === "Room" ? "Hotel rooms" : m.method}</b><small>{m.count} bills · {d.sales ? Math.round(100 * m.amount / d.sales) : 0}%</small></div>
                  <b>{money(m.amount, cur)}</b>
                </div>
              ))}
            </div>
          )}
          {d.waiting > 0 && <p className="sub" style={{ marginTop: 12 }}>{d.waiting} online payment{d.waiting > 1 ? "s are" : " is"} still waiting to be confirmed.</p>}
        </section>
      </div>
      {open && <BillSheet outletId={outletId} bill={open} cur={cur} onClose={() => setOpen(null)} onChanged={() => { day.reload(); }} toast={toast} />}
    </>
  );
}

function BillSheet({ outletId, bill, cur, onClose, onChanged, toast }: { outletId: number; bill: Bill; cur: string; onClose: () => void; onChanged: () => void; toast: T }) {
  const receipt = useLoad<Receipt>(`/api/outlets/${outletId}/orders/${bill.id}/receipt`);
  const refunds = useLoad<Refunds>(`/api/outlets/${outletId}/orders/${bill.id}/refunds`);
  const [mode, setMode] = useState<"full" | "part" | null>(null);
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const r = refunds.data;
  const canRefund = r && r.left > 0 && bill.status !== "Cancelled" && bill.method !== "Tab";

  const print = () => {
    if (!receipt.data) return;
    const w = window.open("", "_blank", "width=420,height=640");
    if (!w) return;
    w.document.write(`<pre style="font:13px/1.35 monospace;margin:16px">${receipt.data.text.replace(/[<&]/g, c => c === "<" ? "&lt;" : "&amp;")}</pre>`);
    w.document.close(); w.focus(); w.print();
  };
  const refund = async () => {
    setBusy(true);
    try {
      const res = await call<{ instruction: string }>(`/api/outlets/${outletId}/orders/${bill.id}/refunds`, { method: "POST",
        body: JSON.stringify({ amount: mode === "part" ? Number(amount) : null, reason }) });
      toast.show(res.instruction || "Refund recorded");
      setMode(null); setReason(""); setAmount("");
      refunds.reload(); onChanged();
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };

  return (
    <Sheet title={`Bill #${bill.number}`} onClose={onClose} wide>
      <div className="o-grid two">
        <div className="o-recipe-sec">
          <h3>Receipt</h3>
          {receipt.data ? <pre style={{ margin: 0, fontSize: 12, lineHeight: 1.35, whiteSpace: "pre-wrap" }}>{receipt.data.text}</pre> : <Loading />}
          <button type="button" className="o-btn" onClick={print} disabled={!receipt.data}><Icon name="Printer" size={16} />Print again</button>
          {bill.method !== "Tab" && bill.method !== "Room" && bill.status !== "AwaitingPayment" && <InvoicePart outletId={outletId} orderId={bill.id} toast={toast} />}
        </div>
        <div className="o-recipe-sec" style={{ alignContent: "start" }}>
          <h3>Refund or void</h3>
          {!r ? <Loading /> : (
            <>
              <div className="o-kv">
                <div><span>Paid</span><b>{money2(r.paid, cur)}</b></div>
                <div><span>Refunded</span><b>{money2(r.refunded, cur)}</b></div>
                <div><span>Can still refund</span><b>{money2(r.left, cur)}</b></div>
              </div>
              {r.refunds.map(x => <div key={x.id} className="o-item"><div><b>{money2(x.amount, cur)} by {x.method}</b><small>{when(x.createdAt)} · {x.reason} · {x.needsConfirm ? "Not confirmed as sent" : x.status}</small></div></div>)}
              {bill.status === "Cancelled" && <p className="sub">This bill was voided: it&apos;s out of sales and the books.</p>}
              {bill.method === "Tab" && <p className="sub">A table round. Refund the table&apos;s final bill instead.</p>}
              {canRefund && !mode && (
                <div className="o-head-actions">
                  <button type="button" className="o-btn danger" onClick={() => setMode("full")}><Icon name="Undo2" size={16} />Refund all{bill.status === "New" ? " (voids it)" : ""}</button>
                  <button type="button" className="o-btn" onClick={() => setMode("part")}>Refund part</button>
                </div>
              )}
              {canRefund && mode && (
                <div className="o-form">
                  {mode === "part" && <label>Amount ({cur}) <input inputMode="decimal" value={amount} onChange={e => setAmount(e.target.value)} placeholder={`up to ${r.left}`} /></label>}
                  <label>Why? <input value={reason} onChange={e => setReason(e.target.value)} placeholder="Wrong dish, cold food, customer cancelled…" /></label>
                  <span className="hint">A full refund before the kitchen starts voids the bill and puts the ingredients back. Cash is handed back from the drawer; eSewa, Khalti and UPI go back to the customer automatically where the provider allows.</span>
                  <div className="o-head-actions">
                    <button type="button" className="o-btn primary" disabled={busy || !reason.trim() || (mode === "part" && !(Number(amount) > 0))} onClick={refund}>
                      {busy ? "Refunding…" : `Refund ${mode === "full" ? money2(r.left, cur) : amount ? money2(Number(amount), cur) : ""}`}
                    </button>
                    <button type="button" className="o-btn" onClick={() => setMode(null)}>Cancel</button>
                  </div>
                </div>
              )}
            </>
          )}
        </div>
      </div>
    </Sheet>
  );
}

function Drawer({ outletId, toast }: { outletId: number; toast: T }) {
  const state = useLoad<TillState>(`/api/outlets/${outletId}/till`, 30_000);
  const [float, setFloat] = useState("");
  const [move, setMove] = useState<"in" | "out" | null>(null);
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const [closing, setClosing] = useState(false);
  const [counted, setCounted] = useState("");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const s = state.data;
  const post = async (path: string, body: object, done: string) => {
    setBusy(true);
    try { await call(`/api/outlets/${outletId}/till/${path}`, { method: "POST", body: JSON.stringify(body) }); toast.show(done); await state.reload(); return true; }
    catch (e) { toast.fail(e); return false; } finally { setBusy(false); }
  };
  if (!s) return state.error ? <p className="err">{state.error}</p> : <Loading />;
  const t = s.open;
  const diff = t && counted !== "" ? Number(counted) - t.expectedCash : null;

  return (
    <div className="o-grid split">
      <section className="o-card">
        {!t ? (
          <>
            <div className="o-card-head"><div><h2>The drawer is closed</h2><p>Count the change you&apos;re starting with and open the drawer. Cash sales, refunds and money in or out are added up from there.</p></div></div>
            <div className="o-form" style={{ maxWidth: 360 }}>
              <label>Opening float <input inputMode="decimal" value={float} onChange={e => setFloat(e.target.value)} placeholder="e.g. 5000" /></label>
              <button type="button" className="o-btn primary big" disabled={busy || float === "" || Number(float) < 0} onClick={() => post("open", { openingFloat: Number(float) }, "Drawer opened").then(ok => ok && setFloat(""))}>
                <Icon name="Sunrise" size={18} />Open the drawer
              </button>
            </div>
          </>
        ) : (
          <>
            <div className="o-card-head">
              <div><h2>Drawer open since {time(t.openedAt)}</h2><p>Opened by {t.openedBy} with a float of {money2(t.openingFloat, t.currency)}.</p></div>
              <Pill tone="ok">Open</Pill>
            </div>
            <div className="o-kpis" style={{ marginBottom: 14 }}>
              <div><span>Float</span><b>{money(t.openingFloat, t.currency)}</b></div>
              <div className="good"><span>Cash sales</span><b>{money(t.cashSales, t.currency)}</b>{t.cashKhata > 0 && <small>and khata paid {money(t.cashKhata, t.currency)}</small>}{t.cashDelivery > 0 && <small>and riders handed in {money(t.cashDelivery, t.currency)}</small>}{t.cashPrepaid !== 0 && <small>and gift cards and wallets {money(t.cashPrepaid, t.currency)}</small>}{t.cashHotel !== 0 && <small>and hotel guests {money(t.cashHotel, t.currency)}</small>}</div>
              <div><span>Refunds and paid out</span><b>{money(t.cashRefunds + t.paidOut, t.currency)}</b><small>put in {money(t.paidIn, t.currency)}</small></div>
              <div><span>Should be in the drawer</span><b>{money2(t.expectedCash, t.currency)}</b></div>
            </div>
            <div className="o-head-actions" style={{ marginBottom: 14 }}>
              <button type="button" className="o-btn" onClick={() => setMove("in")}><Icon name="Plus" size={16} />Put cash in</button>
              <button type="button" className="o-btn" onClick={() => setMove("out")}><Icon name="Minus" size={16} />Pay out</button>
              <button type="button" className="o-btn primary" onClick={() => setClosing(true)}><Icon name="Moon" size={16} />Count and close</button>
            </div>
            <h3 style={{ fontSize: 15, margin: "4px 0 8px" }}>Money in and out</h3>
            {t.movements.length === 0 ? <Empty icon="Banknote" title="No cash moved yet">Use Pay out for small buys like milk or gas, and Put cash in when more change comes from the bank.</Empty> : (
              <div className="o-list">
                {t.movements.map(m => <div key={m.id} className="o-item"><span className="o-avatar"><Icon name={m.in ? "ArrowDown" : "ArrowUp"} size={18} /></span>
                  <div><b>{m.reason}</b><small>{time(m.at)} · {m.by}</small></div><b style={{ color: m.in ? "var(--ok)" : "var(--bad)" }}>{m.in ? "+" : "−"}{money2(m.amount, t.currency)}</b></div>)}
              </div>
            )}
          </>
        )}
      </section>
      <section className="o-card">
        <div className="o-card-head"><h2>Past counts</h2></div>
        {s.recent.length === 0 ? <Empty icon="Moon" title="No closed drawers yet" /> : (
          <div className="o-list">
            {s.recent.map(r => (
              <div key={r.id} className="o-item">
                <div><b>{when(r.closedAt!)}</b><small>{r.closedBy} counted {money2(r.countedCash, r.currency)}{r.note ? ` · ${r.note}` : ""}</small></div>
                {r.difference === 0 ? <Pill tone="ok">Matched</Pill> : <Pill tone="bad">{r.difference! > 0 ? "Over" : "Short"} {money2(Math.abs(r.difference!), r.currency)}</Pill>}
              </div>
            ))}
          </div>
        )}
        <p className="sub" style={{ fontSize: 12.5, marginTop: 12 }}>Paying out, putting cash in and any difference at the count go into Accounts by themselves.</p>
      </section>

      {move && t && (
        <Sheet title={move === "in" ? "Put cash in the drawer" : "Pay out from the drawer"} onClose={() => setMove(null)}>
          <div className="o-form">
            <label>Amount <input inputMode="decimal" autoFocus value={amount} onChange={e => setAmount(e.target.value)} /></label>
            <label>{move === "in" ? "Where it came from" : "What it was for"} <input value={reason} onChange={e => setReason(e.target.value)} placeholder={move === "in" ? "Change from the bank" : "Milk from the corner shop"} /></label>
            <button type="button" className="o-btn primary big" disabled={busy || !(Number(amount) > 0) || !reason.trim()}
              onClick={() => post("moves", { in: move === "in", amount: Number(amount), reason }, "Saved").then(ok => { if (ok) { setMove(null); setAmount(""); setReason(""); } })}>Save</button>
          </div>
        </Sheet>
      )}
      {closing && t && (
        <Sheet title="Count and close the drawer" onClose={() => setClosing(false)}>
          <p className="sub">Count every note and coin in the drawer, then enter the total.</p>
          <div className="o-form">
            <label>Cash counted <input inputMode="decimal" autoFocus value={counted} onChange={e => setCounted(e.target.value)} /></label>
            {diff !== null && <p style={{ margin: 0, fontWeight: 700, color: diff === 0 ? "var(--ok)" : "var(--bad)" }}>
              {diff === 0 ? "It matches. Well done." : `${diff > 0 ? "Over" : "Short"} by ${money2(Math.abs(diff), t.currency)} (should be ${money2(t.expectedCash, t.currency)})`}</p>}
            {diff !== null && diff !== 0 && <label>Why is it different? <input value={note} onChange={e => setNote(e.target.value)} placeholder="Wrong change given, unrecorded pay out…" /></label>}
            <button type="button" className="o-btn primary big" disabled={busy || counted === "" || (diff !== 0 && !note.trim())}
              onClick={() => post("close", { countedCash: Number(counted), note }, "Drawer closed").then(ok => { if (ok) { setClosing(false); setCounted(""); setNote(""); } })}>Close the drawer</button>
          </div>
        </Sheet>
      )}
    </div>
  );
}

/** When the website takes orders, so none come in while the kitchen is closed. */
function OrderHours({ hours, onSave }: { hours: string | null; onSave: (hours: string) => void }) {
  const [from, setFrom] = useState(hours?.slice(0, 5) ?? "");
  const [to, setTo] = useState(hours?.slice(6) ?? "");
  const next = from && to ? `${from}-${to}` : "";
  return (
    <div className="o-form">
      <b>Website order hours</b>
      <div style={{ display: "flex", flexWrap: "wrap", gap: 12 }}>
        <label>From <input type="time" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>To <input type="time" value={to} onChange={e => setTo(e.target.value)} /></label>
      </div>
      <p className="sub" style={{ margin: 0 }}>{hours ? "Outside these hours customers can look at the menu but not order. Closing after midnight works too." : "No hours set: the website takes orders day and night."}</p>
      <div className="o-head-actions">
        <button type="button" className="o-btn" disabled={!next || next === hours || from === to} onClick={() => onSave(next)}>Save hours</button>
        {hours && <button type="button" className="o-btn" onClick={() => onSave("")}>Take orders at any time</button>}
      </div>
    </div>
  );
}

function TillSettings({ outletId, toast }: { outletId: number; toast: T }) {
  const scope = useOutletScope();
  const s = useLoad<Settings>(`/api/outlets/${outletId}/pos/settings`);
  const set = async (path: string, body: object, label: string) => {
    try { await call(`/api/outlets/${outletId}/${path}`, { method: "PUT", body: JSON.stringify(body) }); toast.show(label); s.reload(); } catch (e) { toast.fail(e); }
  };
  if (!s.data) return s.error ? <p className="err">{s.error}</p> : <Loading />;
  const d = s.data;
  return (
    <div className="o-grid two">
      <section className="o-card">
        <div className="o-card-head"><h2>Taking orders</h2></div>
        {scope.has("Online") && <Toggle on={d.onlineOrdering} label="Website orders" help="Customers can order for pickup or delivery on the website. Pause it when the kitchen is swamped."
          onChange={on => set("online-ordering", { open: on }, on ? "Website orders open" : "Website orders paused")} />}
        {scope.has("Online") && <OrderHours key={d.orderHours ?? ""} hours={d.orderHours} onSave={hours => set("online-ordering", { open: d.onlineOrdering, hours }, hours ? `Website orders from ${hours.replace("-", " to ")}` : "Website orders at any time")} />}
        <Toggle on={d.qrOrdering} label="Table QR ordering" help="Guests at a table with an open bill can order from their phone."
          onChange={on => set("qr-ordering", { on }, on ? "QR ordering on" : "QR ordering off")} />
        {scope.has("Online") && <Toggle on={d.autoAssign} label="Give deliveries to riders automatically" help="The nearest free rider on duty gets each new delivery."
          onChange={on => set("dispatch", { on }, on ? "Automatic assignment on" : "Automatic assignment off")} />}
      </section>
      <PayQrCard outletId={outletId} toast={toast} />
      {scope.outlet?.countryCode === "NP" && scope.has("Hotel") && <section className="o-card">
        <div className="o-card-head"><div><h2>Hotel rooms</h2><p>Does this restaurant belong to a hotel or guest house? Take bookings, keep the guest register, and put dinners on the guest&apos;s room.</p></div></div>
        <a className="o-btn" href="/hotel-desk/rooms"><Icon name="BedDouble" size={16} />Rooms &amp; prices</a>
      </section>}
      <section className="o-card">
        <div className="o-card-head"><h2>Devices</h2></div>
        <div className="o-list">
          <div className="o-item"><span className="o-avatar"><Icon name="ShoppingCart" size={18} /></span><div><b>Till phones and tablets</b><small>Cashiers sign in on the <BrandName /> staff app. It keeps taking orders without internet and sends them when it&apos;s back.</small></div></div>
          <div className="o-item"><span className="o-avatar"><Icon name="ChefHat" size={18} /></span><div><b>Kitchen screen</b><small>{d.hasKitchenScreen ? "A kitchen tablet is linked and gets tickets over the outlet's own Wi-Fi when the internet is down." : "No kitchen tablet linked for offline tickets yet. Link one from the Kitchen tab of the staff app."}</small></div></div>
          <div className="o-item"><span className="o-avatar"><Icon name="Printer" size={18} /></span><div><b>Receipt printer</b><small>80 mm Bluetooth LE thermal printers pair from the staff app. From this site, receipts print through the browser.</small></div></div>
        </div>
        <p className="sub" style={{ fontSize: 12.5, marginTop: 12 }}>Bookings are switched on and off under Tables &amp; bookings. {scope.has("Regulars") ? "Offers and prices" : "Prices"} are set by head office.</p>
      </section>
    </div>
  );
}

/** The picture of the outlet's own bank or wallet QR, shown at the till for customers to scan. */
function PayQrCard({ outletId, toast }: { outletId: number; toast: T }) {
  const url = `/api/outlets/${outletId}/pay-qr`;
  const qr = useLoad<{ url: string | null; name: string | null }>(url);
  const [name, setName] = useState("");
  const [busy, setBusy] = useState(false);
  const file = useRef<HTMLInputElement>(null);
  const d = qr.data;
  const add = async (f: File | undefined) => {
    if (!f) return;
    setBusy(true);
    try { qr.setData(await upload(url, f, f.name, name.trim() ? { name } : {})); toast.show("Payment QR saved"); setName(""); }
    catch (e) { toast.fail(e); } finally { setBusy(false); if (file.current) file.current.value = ""; }
  };
  const remove = () => call<{ url: null; name: null }>(url, { method: "DELETE" }).then(r => { qr.setData(r); toast.show("Payment QR removed"); }).catch(toast.fail);
  return (
    <section className="o-card">
      <div className="o-card-head"><div><h2>Your payment QR</h2><p>The Fonepay, NepalPay, eSewa, Khalti or bank QR you already use. The till shows it, and the cashier types the transaction number.</p></div></div>
      {!d ? <Loading /> : (
        <div className="o-form">
          {d.url && <div className="pay-qr">
            {/* eslint-disable-next-line @next/next/no-img-element */}
            <img src={API_URL + d.url} alt="Your payment QR" />
            <div><b>{d.name ?? "No name given"}</b><p className="sub" style={{ marginTop: 4 }}>Scan it with your own phone once, to be sure the money goes to you.</p>
              <button type="button" className="o-btn small danger" onClick={remove}>Remove it</button></div>
          </div>}
          <label>Name the customer sees when paying (optional)<input value={name} maxLength={60} onChange={e => setName(e.target.value)} placeholder="Himalayan Kitchen Pvt Ltd" /></label>
          <input ref={file} type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={e => add(e.target.files?.[0])} />
          <div><button type="button" className="o-btn" disabled={busy} onClick={() => file.current?.click()}><Icon name="QrCode" size={16} />{d.url ? "Replace the picture" : "Add the picture"}</button></div>
        </div>
      )}
    </section>
  );
}
