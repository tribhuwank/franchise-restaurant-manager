"use client";
import { useEffect, useMemo, useState } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { since, useOutlets } from "@ng/ui/outlets";

type Order = { id: number; outletId: number; number: number; type: string; status: string; paymentMethod: string; currency: string; total: number;
  createdAt: string; lines: { name: string; quantity: number }[]; tableName?: string | null; kind?: string; channel?: string | null };

const FILTERS = [
  { key: "all", label: "All", match: () => true },
  { key: "waiting", label: "Waiting", match: (o: Order) => o.status === "New" || o.status === "AwaitingPayment" },
  { key: "kitchen", label: "In the kitchen", match: (o: Order) => o.status === "Preparing" },
  { key: "ready", label: "Ready", match: (o: Order) => o.status === "Ready" },
  { key: "done", label: "Served", match: (o: Order) => o.status === "Served" },
  { key: "cancelled", label: "Cancelled", match: (o: Order) => o.status === "Cancelled" },
] as const;
const STATUS: Record<string, [string, string]> = {
  AwaitingPayment: ["Awaiting payment", "warn"], New: ["New", "warn"], Preparing: ["Preparing", "info"], Ready: ["Ready", "ok"], Served: ["Served", "done"], Cancelled: ["Cancelled", "bad"],
};
const WHERE: Record<string, string> = { DineIn: "Dine in", Takeaway: "Takeaway", Delivery: "Delivery" };
const PAGE = 15;

export default function Orders() {
  const { outlets, error: outletError } = useOutlets();
  const [outlet, setOutlet] = useState<number | "all">("all");
  const [filter, setFilter] = useState<(typeof FILTERS)[number]["key"]>("all");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(0);
  const [orders, setOrders] = useState<Order[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);

  useEffect(() => { const t = setInterval(() => setTick(n => n + 1), 30_000); return () => clearInterval(t); }, []);
  useEffect(() => {
    if (!outlets) return;
    let live = true;
    const ids = outlet === "all" ? outlets.map(o => o.id) : [outlet];
    Promise.all(ids.map(id => call<Order[]>(`/api/outlets/${id}/orders`)))
      .then(lists => { if (live) { setOrders(lists.flat().filter(o => o.kind !== "TabBill").sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))); setError(null); } })
      .catch(e => { if (live && !(e instanceof SignedOut)) setError(String(e?.message ?? e)); });
    return () => { live = false; };
  }, [outlets, outlet, tick]);

  const names = useMemo(() => new Map((outlets ?? []).map(o => [o.id, o.name])), [outlets]);
  const q = search.trim().toLowerCase();
  const searched = (orders ?? []).filter(o => !q || String(o.number).includes(q) || o.lines.some(l => l.name.toLowerCase().includes(q)) || (o.tableName ?? "").toLowerCase().includes(q));
  const shown = searched.filter(FILTERS.find(f => f.key === filter)!.match);
  const pages = Math.max(1, Math.ceil(shown.length / PAGE));
  const at = Math.min(page, pages - 1);
  const sameCurrency = outlet !== "all";
  const paid = searched.filter(o => o.status !== "Cancelled" && o.status !== "AwaitingPayment");
  const total = paid.reduce((a, o) => a + o.total, 0);

  if (outletError || error) return <p className="err">Can&apos;t load orders: {outletError ?? error}</p>;
  return (
    <div className="dash">
      <div className="dash-head">
        <div><h1>Orders</h1><p className="sub">The latest 200 orders per outlet, refreshed every 30 seconds.</p></div>
        <label className="search"><Icon name="Search" size={16} /><input placeholder="Order number, dish or table" value={search} onChange={e => { setSearch(e.target.value); setPage(0); }} /></label>
      </div>
      <div className="chips">
        <button type="button" className={`chip${outlet === "all" ? " on" : ""}`} onClick={() => { setOutlet("all"); setPage(0); }}>All outlets</button>
        {(outlets ?? []).map(o => <button key={o.id} type="button" className={`chip${outlet === o.id ? " on" : ""}`} onClick={() => { setOutlet(o.id); setPage(0); }}>{o.name}</button>)}
      </div>
      <section className="stat-row four">
        <div className="stat"><i className="dot orange"><Icon name="Receipt" /></i><b>{orders ? searched.length : "…"}</b><span>Orders</span></div>
        <div className="stat"><i className="dot yellow"><Icon name="Clock" /></i><b>{orders ? searched.filter(FILTERS[1].match).length + searched.filter(FILTERS[2].match).length : "…"}</b><span>Open now</span></div>
        <div className="stat"><i className="dot mint"><Icon name="TrendingUp" /></i><b className="smaller">{orders ? (sameCurrency ? money(total, outlets?.find(o => o.id === outlet)?.currency) : paid.length) : "…"}</b><span>{sameCurrency ? "Paid sales" : "Paid orders"}</span></div>
        <div className="stat"><i className="dot salmon"><Icon name="TriangleAlert" /></i><b>{orders ? searched.filter(o => o.status === "Cancelled").length : "…"}</b><span>Cancelled</span></div>
      </section>
      <section className="panel">
        <div className="pills" role="tablist">
          {FILTERS.map(f => (
            <button key={f.key} type="button" role="tab" aria-selected={filter === f.key} className={filter === f.key ? "on" : undefined} onClick={() => { setFilter(f.key); setPage(0); }}>
              {f.label}<span>{searched.filter(f.match).length}</span>
            </button>
          ))}
        </div>
        {!orders ? <p className="sub">Loading…</p> : shown.length === 0 ? <p className="empty">No orders here.</p> : (
          <>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Order</th><th>Outlet</th><th>Items</th><th>Where</th><th>Payment</th><th className="num">Total</th><th>Status</th><th>Placed</th></tr></thead>
                <tbody>
                  {shown.slice(at * PAGE, at * PAGE + PAGE).map(o => {
                    const [label, tone] = STATUS[o.status] ?? [o.status, "done"];
                    const items = o.lines.map(l => `${l.quantity}× ${l.name}`).join(", ");
                    return (
                      <tr key={`${o.outletId}-${o.id}`}>
                        <td><b>#{o.number}</b></td><td>{names.get(o.outletId)}</td>
                        <td className="clip" title={items}>{items}</td>
                        <td>{o.tableName ?? WHERE[o.type] ?? o.type}{o.channel ? ` · ${o.channel}` : ""}</td>
                        <td><span className="badge">{o.paymentMethod}</span></td>
                        <td className="num">{money(o.total, o.currency)}</td>
                        <td><span className={`badge ${tone}`}>{label}</span></td>
                        <td className="sub nowrap">{since(o.createdAt)}{since(o.createdAt) === "just now" ? "" : " ago"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
            <div className="pager">
              <span className="sub">{at * PAGE + 1}–{Math.min(shown.length, at * PAGE + PAGE)} of {shown.length}</span>
              <div>
                <button type="button" className="small" disabled={at === 0} onClick={() => setPage(at - 1)}>Previous</button>
                <button type="button" className="small" disabled={at >= pages - 1} onClick={() => setPage(at + 1)}>Next</button>
              </div>
            </div>
          </>
        )}
      </section>
    </div>
  );
}
