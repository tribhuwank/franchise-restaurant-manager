"use client";
import NextLink from "next/link";
import { useEffect, useRef, useState } from "react";
import { call } from "@ng/ui/api";
import { beep } from "@ng/ui/beep";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, PageHead, Pill, time, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { Floor, type Table } from "../tables/floor";

type Round = { id: number; number: number; status: "New" | "Preparing" | "Ready"; kind: string; tableName: string | null; createdAt: string; note: string | null; lines: { name: string; quantity: number }[] };
type Day = { bookings: { id: number; name: string; partySize: number; at: string; status: string; table: string | null }[]; waiting: { id: number }[] };
const LATE = 20;

/** The table manager's dashboard: food to carry out, guests who are calling, every table, and who is coming next. */
export default function FloorDashboard() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const toast = useToast();
  const tables = useLoad<Table[]>(id ? `/api/outlets/${id}/tables` : null, 10_000);
  const orders = useLoad<Round[]>(id ? `/api/outlets/${id}/orders?open=true` : null, 8_000);
  const day = useLoad<Day>(id ? `/api/outlets/${id}/bookings` : null, 60_000);
  const [sound, setSound] = useState(true);
  const rounds = (orders.data ?? []).filter(o => o.kind === "TabRound").sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));
  const ready = rounds.filter(o => o.status === "Ready"), cooking = rounds.filter(o => o.status !== "Ready");
  const live = (tables.data ?? []).filter(t => t.active), busy = live.filter(t => t.tab), calls = busy.filter(t => t.call);

  // Beep when food becomes ready or a table calls, not for what was already there when the page opened.
  const seen = useRef<Set<string> | null>(null);
  const loaded = !!orders.data && !!tables.data;
  const now = [...ready.map(o => `r${o.id}`), ...calls.map(t => `c${t.id}`)].join();
  useEffect(() => {
    if (!loaded) return;
    const keys = now ? now.split(",") : [];
    if (sound && seen.current && keys.some(k => !seen.current!.has(k))) beep();
    seen.current = new Set(keys);
  }, [now, loaded, sound]);

  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask your manager to set it.</p>;
  if (!id || !tables.data) return tables.error ? <p className="err">{tables.error}</p> : <Loading what="Loading your tables" />;
  const serve = (o: Round) => call(`/api/outlets/${id}/orders/${o.id}/advance?from=${o.status}`, { method: "POST" })
    .then(() => { toast.show(`Order #${o.number} served`); orders.reload(); }).catch(toast.fail);
  const answer = (t: Table) => call(`/api/outlets/${id}/tables/${t.id}/call/done`, { method: "POST" }).then(() => tables.reload()).catch(toast.fail);
  const next = (day.data?.bookings ?? []).filter(b => b.status === "Booked").sort((a, b) => Date.parse(a.at) - Date.parse(b.at));
  const what = (o: Round) => o.lines.map(l => `${l.quantity}× ${l.name}`).join(", ");

  return (
    <>
      <PageHead title="My tables" sub="Food to carry out, tables that are calling, and every table at a glance.">
        <button type="button" className="o-btn" aria-pressed={sound} onClick={() => setSound(!sound)}><Icon name="Bell" size={16} />{sound ? "Sound on" : "Sound off"}</button>
      </PageHead>
      <div className="o-kpis">
        <div className={ready.length ? "good" : ""}><span>Ready to serve</span><b>{ready.length}</b><small>{cooking.length} still cooking</small></div>
        <div className={calls.length ? "bad" : ""}><span>Tables calling</span><b>{calls.length}</b><small>from the QR code on the table</small></div>
        <div><span>Tables taken</span><b>{busy.length} / {live.length}</b><small>{busy.reduce((n, t) => n + t.tab!.covers, 0)} guests seated</small></div>
        <div><span>Bookings to come</span><b>{next.length}</b><small>{day.data?.waiting.length ?? 0} waiting for a table</small></div>
      </div>
      {calls.length > 0 && (
        <section className="o-card">
          <div className="o-card-head"><h2>Tables calling</h2></div>
          <div className="o-list">{calls.map(t => (
            <div key={t.id} className="o-item urgent"><span className="o-avatar">{t.name}</span>
              <div><b>{t.call === "bill" ? "Wants the bill" : "Asks for staff"}</b><small>{t.callAt ? `${minsAgo(t.callAt)} min ago` : ""}{t.call === "bill" ? " · the cashier takes the payment" : ""}</small></div>
              <button type="button" className="o-btn small primary" onClick={() => answer(t)}><Icon name="Check" size={16} />Done</button></div>
          ))}</div>
        </section>
      )}
      <div className="o-grid split">
        <section className="o-card">
          <div className="o-card-head"><h2>Ready to serve</h2><p>The kitchen has finished these.</p></div>
          {ready.length === 0 ? <Empty icon="Utensils" title="Nothing to carry out">Food shows here, with a beep, when the kitchen marks it ready.</Empty> : (
            <div className="o-list">{ready.map(o => (
              <div key={o.id} className="o-item"><span className="o-avatar">{o.tableName}</span>
                <div><b>{what(o)}</b><small>Order #{o.number}{o.note ? ` · ${o.note}` : ""}</small></div>
                <button type="button" className="o-btn small primary" onClick={() => serve(o)}><Icon name="Check" size={16} />Served</button></div>
            ))}</div>
          )}
        </section>
        <section className="o-card">
          <div className="o-card-head"><h2>In the kitchen</h2></div>
          {cooking.length === 0 ? <p className="sub">No table is waiting for food.</p> : (
            <div className="o-list">{cooking.map(o => { const m = minsAgo(o.createdAt); return (
              <div key={o.id} className="o-item"><span className="o-avatar">{o.tableName}</span>
                <div><b>{what(o)}</b><small>{o.status === "New" ? "Not started" : "Cooking"} · {m} min</small></div>{m >= LATE && <Pill tone="bad">Slow</Pill>}</div>); })}</div>
          )}
        </section>
      </div>
      <Floor outletId={id} tables={tables} cur={scope.outlet?.countryCode === "IN" ? "INR" : "NPR"} toast={toast} />
      {next.length > 0 && (
        <section className="o-card">
          <div className="o-card-head"><h2>Coming next</h2><NextLink className="o-btn small" href="/outlet/tables">All bookings</NextLink></div>
          <div className="o-list">{next.slice(0, 4).map(b => (
            <div key={b.id} className="o-item"><span className="o-avatar">{time(b.at)}</span><div><b>{b.name} · {b.partySize} guests</b><small>{b.table ? `Table ${b.table}` : "No table picked yet"}</small></div></div>
          ))}</div>
        </section>
      )}
      {toast.node}
    </>
  );
}
