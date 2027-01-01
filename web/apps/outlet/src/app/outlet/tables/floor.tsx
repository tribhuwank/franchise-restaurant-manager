"use client";
import { useState } from "react";
import NextLink from "next/link";
import { useRouter } from "next/navigation";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, money, money2, Pill, Sheet, time, useLoad, type useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { CASH, PayMethod, payBody, payReady, payWords, type Pay } from "@ng/ui/pay-method";

export type Table = { id: number; name: string; seats: number; area: string | null; sortOrder: number; active: boolean;
  tab: { id: number; covers: number; openedAt: string; rounds: number; total: number; billing: boolean } | null; call: string | null; callAt: string | null };
type TabLine = { menuItemId: number; name: string; quantity: number; unitPrice: number };
type TabDto = { id: number; tableName: string; covers: number; status: string; openedAt: string; currency: string; remaining: TabLine[]; remainingTotal: number;
  rounds: { id: number; number: number; status: string; lines: { menuItemId: number; name: string; quantity: number }[] }[]; bills: { id: number; number: number; total: number; paymentMethod: string; status: string }[] };
type T = ReturnType<typeof useToast>;

/** Every table by area: who is sitting where, and one tap to seat guests, add dishes or see the bill. */
export function Floor({ outletId, tables, cur, toast }: { outletId: number; tables: ReturnType<typeof useLoad<Table[]>>; cur: string; toast: T }) {
  const [open, setOpen] = useState<Table | null>(null);
  const [seat, setSeat] = useState<Table | null>(null);
  const [covers, setCovers] = useState(2);
  const router = useRouter();
  if (!tables.data) return tables.error ? <p className="err">{tables.error}</p> : <Loading what="Loading tables" />;
  const list = tables.data.filter(t => t.active);
  if (list.length === 0) return <div className="o-card"><Empty icon="Armchair" title="No tables yet">The manager adds them under Tables &amp; bookings, Set up.</Empty></div>;
  const areas = Array.from(new Set(list.map(t => t.area ?? "Dining room")));
  const doneCall = (t: Table) => call(`/api/outlets/${outletId}/tables/${t.id}/call/done`, { method: "POST" }).then(() => tables.reload()).catch(toast.fail);
  const openTab = async () => {
    if (!seat) return;
    try { await call(`/api/outlets/${outletId}/tables/${seat.id}/tabs`, { method: "POST", body: JSON.stringify({ covers }) }); toast.show(`Table ${seat.name} seated`); setSeat(null); tables.reload(); router.push(`/outlet/till?table=${seat.id}`); }
    catch (e) { toast.fail(e); }
  };

  return (
    <>
      {areas.map(a => (
        <section key={a} className="o-card" style={{ marginBottom: 16 }}>
          <div className="o-card-head"><h2>{a}</h2><p>Tap a free table to seat guests, or a busy one to see its bill.</p></div>
          <div className="o-floor">
            {list.filter(t => (t.area ?? "Dining room") === a).map(t => (
              <button key={t.id} type="button" className={`o-tablecard${t.tab ? " busy" : ""}${t.call ? " call" : ""}`} onClick={() => t.tab ? setOpen(t) : setSeat(t)}>
                <small>Table</small><b>{t.name}</b>
                {t.tab ? <><span>{t.tab.covers} guests · {minsAgo(t.tab.openedAt)} min</span><span><b style={{ fontSize: 15 }}>{money(t.tab.total, cur)}</b> · {t.tab.rounds} {t.tab.rounds === 1 ? "round" : "rounds"}</span></>
                  : <span style={{ color: "var(--ok)" }}>Free · {t.seats} seats</span>}
                {t.call && <Pill tone="bad">{t.call === "bill" ? "Wants the bill" : "Calling staff"}</Pill>}
                {t.tab?.billing && <Pill tone="info">Being billed</Pill>}
              </button>
            ))}
          </div>
        </section>
      ))}
      {seat && (
        <Sheet title={`Seat guests at table ${seat.name}`} onClose={() => setSeat(null)}>
          <div className="o-field">How many guests?
            <div className="o-choice">{[1, 2, 3, 4, 5, 6, 8, 10].map(n => <button key={n} type="button" aria-pressed={covers === n} onClick={() => setCovers(n)}>{n}</button>)}</div>
          </div>
          <button type="button" className="o-btn primary big" onClick={openTab}>Seat {covers} guest{covers === 1 ? "" : "s"} and take their order</button>
          <p className="sub">Guests can also order from the QR code on the table.</p>
        </Sheet>
      )}
      {open?.tab && <TabSheet outletId={outletId} table={open} free={list.filter(t => !t.tab)} onClose={() => setOpen(null)} onDone={() => { setOpen(null); tables.reload(); }} onCall={doneCall} toast={toast} />}
    </>
  );
}

/** One table's guests: what they ordered, more dishes, another table, and the bill for whoever may take money. */
export function TabSheet({ outletId, table, free, onClose, onDone, onCall, toast }: { outletId: number; table: Table; free: Table[]; onClose: () => void; onDone: () => void; onCall: (t: Table) => void; toast: T }) {
  const tab = useLoad<TabDto>(`/api/outlets/${outletId}/tabs/${table.tab!.id}`);
  const { role, manager } = useOutletScope();
  const takesMoney = role !== "TableManager";
  const [off, setOff] = useState<{ round: number; item: number; name: string; max: number; quantity: number; reason: string } | null>(null);
  const [pay, setPay] = useState<Pay>(CASH);
  const [busy, setBusy] = useState(false);
  const t = tab.data;
  const bill = async () => {
    setBusy(true);
    try {
      await call(`/api/outlets/${outletId}/tabs/${t!.id}/bills`, { method: "POST", body: JSON.stringify({ bills: [payBody(pay)] }) });
      toast.show(`Table ${table.name}: ${payWords(pay).toLowerCase()}`);
      onDone(); // the server frees the table once everything on it is paid
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  const takeOff = async () => {
    if (!off) return;
    setBusy(true);
    try {
      const left = await call<TabDto>(`/api/outlets/${outletId}/orders/${off.round}/remove-item`, { method: "POST", body: JSON.stringify({ menuItemId: off.item, quantity: off.quantity, reason: off.reason }) });
      toast.show(`${off.quantity} × ${off.name} taken off table ${table.name}`);
      setOff(null);
      if (left.status === "Open") tab.reload(); else onDone();
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  const move = (tableId: number) => call(`/api/outlets/${outletId}/tabs/${t!.id}`, { method: "PUT", body: JSON.stringify({ tableId }) })
    .then(() => { toast.show(`Moved to table ${free.find(f => f.id === tableId)?.name}`); onDone(); }).catch(toast.fail);
  const close = () => call(`/api/outlets/${outletId}/tabs/${t!.id}/close`, { method: "POST", body: JSON.stringify({ force: false }) })
    .then(() => { toast.show(`Table ${table.name} is free`); onDone(); }).catch(toast.fail);

  return (
    <Sheet title={`Table ${table.name}`} onClose={onClose}>
      {!t ? <Loading /> : (
        <>
          <p className="sub">{t.covers} guests since {time(t.openedAt)} · {t.rounds.length} {t.rounds.length === 1 ? "round" : "rounds"} sent to the kitchen</p>
          {table.call && <button type="button" className="o-btn" onClick={() => onCall(table)}><Icon name="Check" size={16} />Seen the call</button>}
          <div className="o-head-actions">
            <NextLink href={`/outlet/till?table=${table.id}`} className="o-btn primary"><Icon name="Plus" size={16} />Add dishes</NextLink>
            {free.length > 0 && <select className="o-input" style={{ width: "auto" }} value="" aria-label="Move the guests to another table" onChange={e => move(Number(e.target.value))}>
              <option value="">Move to…</option>{free.map(f => <option key={f.id} value={f.id}>Table {f.name} · {f.seats} seats</option>)}
            </select>}
          </div>
          <div className="o-sums" style={{ padding: 0 }}>
            {t.remaining.map(l => <div key={l.menuItemId}><span>{l.quantity} × {l.name}</span><span>{money2(l.unitPrice * l.quantity, t.currency)}</span></div>)}
            <div className="total"><span>Still to pay</span><span>{money2(t.remainingTotal, t.currency)}</span></div>
          </div>
          {manager && t.remaining.length > 0 && (off ? (
            <div className="o-form">
              <b>Take {off.name} off the bill</b>
              {off.max > 1 && <label>How many? <input type="number" min={1} max={off.max} value={off.quantity} onChange={e => setOff({ ...off, quantity: Math.min(off.max, Math.max(1, Number(e.target.value) || 1)) })} /></label>}
              <label>Why? <input value={off.reason} maxLength={200} autoFocus onChange={e => setOff({ ...off, reason: e.target.value })} placeholder="Sent back, cold" /></label>
              <div className="o-head-actions">
                <button type="button" className="o-btn primary" disabled={busy || off.reason.trim().length < 3} onClick={takeOff}>Take it off</button>
                <button type="button" className="o-btn" onClick={() => setOff(null)}>Keep it</button>
              </div>
            </div>
          ) : (
            <label className="o-field">Something sent back or ordered by mistake?
              <select className="o-input" value="" onChange={e => {
                const [round, item] = e.target.value.split("-").map(Number);
                const l = t.rounds.find(r => r.id === round)?.lines.find(x => x.menuItemId === item);
                if (l) setOff({ round, item, name: l.name, max: Math.min(l.quantity, t.remaining.find(x => x.menuItemId === item)?.quantity ?? 0), quantity: 1, reason: "" });
              }}>
                <option value="">Take a dish off the bill…</option>
                {t.rounds.filter(r => r.status !== "Cancelled").flatMap(r => r.lines.filter(l => t.remaining.some(x => x.menuItemId === l.menuItemId))
                  .map(l => <option key={`${r.id}-${l.menuItemId}`} value={`${r.id}-${l.menuItemId}`}>{l.quantity} × {l.name} (order #{r.number})</option>))}
              </select>
            </label>
          ))}
          {t.bills.length > 0 && <p className="sub">Paid already: {t.bills.map(b => `#${b.number} ${money(b.total, t.currency)} (${b.paymentMethod})`).join(", ")}</p>}
          {t.remaining.length > 0 ? !takesMoney ? <p className="sub">The guests pay at the counter: the cashier takes the bill for table {table.name}.</p> : (
            <>
              <PayMethod outletId={outletId} total={t.remainingTotal} cur={t.currency} value={pay} onChange={setPay} />
              <button type="button" className="o-btn primary big" disabled={busy || !payReady(pay)} onClick={bill}>{busy ? "Billing…" : `${payWords(pay)}: ${money2(t.remainingTotal, t.currency)}`}</button>
              <p className="sub" style={{ fontSize: 12.5 }}>Splitting a bill and offers are done on the till app.</p>
            </>
          ) : <button type="button" className="o-btn primary big" onClick={close}>Guests have left, free the table</button>}
        </>
      )}
    </Sheet>
  );
}
