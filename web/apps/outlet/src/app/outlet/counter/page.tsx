"use client";
import NextLink from "next/link";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, money, PageHead, Pill, time, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { TabSheet, type Table } from "../tables/floor";

type Order = { id: number; number: number; type: string; status: string; kind: string; createdAt: string; total: number; currency: string; paymentMethod: string;
  online: boolean; channel: string | null; contactName: string | null; lines: { name: string; quantity: number }[] };
type Drawer = { open: { openedAt: string; openedBy: string; expectedCash: number; currency: string } | null };
type Delivery = { id: number; status: string };

/** The cashier's dashboard: food to hand over, tables to bill, deliveries that need a rider, and the cash drawer. */
export default function CounterDashboard() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const toast = useToast();
  const orders = useLoad<Order[]>(id ? `/api/outlets/${id}/orders?open=true` : null, 10_000);
  const unpaid = useLoad<Order[]>(id ? `/api/outlets/${id}/orders?awaitingPayment=true` : null, 20_000);
  const tables = useLoad<Table[]>(id ? `/api/outlets/${id}/tables` : null, 15_000);
  const till = useLoad<Drawer>(id ? `/api/outlets/${id}/till` : null, 60_000);
  const rides = useLoad<Delivery[]>(id && scope.has("Online") ? `/api/outlets/${id}/deliveries` : null, 20_000);
  const [bill, setBill] = useState<Table | null>(null);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask your manager to set it.</p>;
  if (!id || !orders.data || !tables.data) return orders.error || tables.error ? <p className="err">{orders.error ?? tables.error}</p> : <Loading what="Loading the counter" />;

  // Tables are served by the floor and deliveries leave with a rider, so what's left is handed over here.
  const mine = orders.data.filter(o => o.kind !== "TabRound" && o.type !== "Delivery").sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));
  const ready = mine.filter(o => o.status === "Ready");
  const cur = scope.outlet?.countryCode === "IN" ? "INR" : "NPR";
  const busy = tables.data.filter(t => t.tab && t.active).sort((a, b) => Number(b.call === "bill") - Number(a.call === "bill") || Date.parse(a.tab!.openedAt) - Date.parse(b.tab!.openedAt));
  const asking = busy.filter(t => t.call === "bill").length;
  const waiting = (rides.data ?? []).filter(j => j.status === "Waiting").length;
  const drawer = till.data?.open;
  const hand = (o: Order) => call(`/api/outlets/${id}/orders/${o.id}/advance?from=${o.status}`, { method: "POST" })
    .then(() => { toast.show(`Order #${o.number} handed over`); orders.reload(); }).catch(toast.fail);
  const seen = (t: Table) => call(`/api/outlets/${id}/tables/${t.id}/call/done`, { method: "POST" }).then(() => tables.reload()).catch(toast.fail);
  const who = (o: Order) => o.contactName ?? o.channel ?? (o.online ? "Website" : o.type === "DineIn" ? "Eating in" : "Takeaway");

  return (
    <>
      <PageHead title="Counter" sub="Orders to hand over, tables to bill, and the cash drawer." />
      {till.data && !drawer && <p className="notice">The cash drawer is closed. <NextLink href="/outlet/pos">Count the float and open it</NextLink> before you take cash.</p>}
      <div className="o-kpis">
        <div className={ready.length ? "good" : ""}><span>Ready to hand over</span><b>{ready.length}</b><small>{mine.length - ready.length} in the kitchen</small></div>
        <div className={asking ? "bad" : ""}><span>Asking for the bill</span><b>{asking}</b><small>{busy.length} tables open, {money(busy.reduce((n, t) => n + t.tab!.total, 0), cur)}</small></div>
        {scope.has("Online") && <div className={waiting ? "bad" : ""}><span>Deliveries without a rider</span><b>{waiting}</b><small><NextLink href="/outlet/deliveries">Give them to riders</NextLink></small></div>}
        <div><span>Cash drawer</span><b>{drawer ? money(drawer.expectedCash, drawer.currency) : till.data ? "Closed" : "–"}</b><small>{drawer ? `open since ${time(drawer.openedAt)}, ${drawer.openedBy}` : <NextLink href="/outlet/pos">Open it</NextLink>}</small></div>
      </div>
      <div className="o-grid split">
        <section className="o-card">
          <div className="o-card-head"><h2>Counter orders</h2><p>Ready ones first.</p></div>
          {mine.length === 0 ? <Empty icon="ShoppingBag" title="No counter orders waiting"><NextLink href="/outlet/till">Take an order</NextLink></Empty> : (
            <div className="o-list">{[...ready, ...mine.filter(o => o.status !== "Ready")].map(o => (
              <div key={o.id} className="o-item"><span className="o-avatar">#{String(o.number).slice(-3)}</span>
                <div><b>{o.lines.map(l => `${l.quantity}× ${l.name}`).join(", ")}</b><small>{who(o)} · {money(o.total, o.currency)} · {minsAgo(o.createdAt)} min</small></div>
                {o.status === "Ready" ? <button type="button" className="o-btn small primary" onClick={() => hand(o)}><Icon name="Check" size={16} />Handed over</button>
                  : <Pill tone={o.status === "New" ? "mute" : "warn"}>{o.status === "New" ? "Not started" : "Cooking"}</Pill>}</div>
            ))}</div>
          )}
          {(unpaid.data?.length ?? 0) > 0 && <p className="sub" style={{ marginTop: 12 }}>{unpaid.data!.length} order{unpaid.data!.length > 1 ? "s" : ""} still waiting for an online payment: {unpaid.data!.slice(0, 5).map(o => `#${o.number} ${money(o.total, o.currency)}`).join(", ")}.</p>}
        </section>
        <section className="o-card">
          <div className="o-card-head"><h2>Tables to bill</h2></div>
          {busy.length === 0 ? <p className="sub">No table is open.</p> : (
            <div className="o-list">{busy.map(t => (
              <div key={t.id} className={`o-item${t.call === "bill" ? " urgent" : ""}`}><span className="o-avatar">{t.name}</span>
                <div><b>{money(t.tab!.total, cur)}</b><small>{t.tab!.covers} guests · {minsAgo(t.tab!.openedAt)} min{t.call === "bill" ? " · wants the bill" : ""}</small></div>
                <button type="button" className={`o-btn small${t.call === "bill" ? " primary" : ""}`} onClick={() => setBill(t)}>Bill</button></div>
            ))}</div>
          )}
        </section>
      </div>
      {bill && <TabSheet outletId={id} table={bill} free={tables.data.filter(t => t.active && !t.tab)} onClose={() => setBill(null)} onDone={() => { setBill(null); tables.reload(); till.reload(); }} onCall={seen} toast={toast} />}
      {toast.node}
    </>
  );
}
