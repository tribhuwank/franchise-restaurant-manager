"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { money2, Pill, Sheet, useLoad, when, type useToast } from "@ng/ui/outlet-kit";

type Due = { orderId: number; number: number; name: string | null; phone: string | null; todo: "Refund" | "Confirm"; why: "Cancelled" | "NotDelivered" | "Refund"; refundId: number | null;
  method: string; amount: number; currency: string; since: string; dueBy: string; daysLeft: number; overdue: boolean; error: string | null };
const WHY = { Cancelled: "Order cancelled", NotDelivered: "Not delivered", Refund: "Refund given" };
const left = (d: Due) => d.overdue ? "Overdue" : d.daysLeft === 0 ? "Due today" : `${d.daysLeft} day${d.daysLeft === 1 ? "" : "s"} left`;

/** Customers who paid and are still owed their money: refund them, or say that a refund sent by hand has gone. */
export function RefundsDue({ outletId, toast, onChanged }: { outletId: number; toast: ReturnType<typeof useToast>; onChanged: () => void }) {
  const list = useLoad<Due[]>(`/api/outlets/${outletId}/refunds-due`, 60_000);
  const [open, setOpen] = useState<Due | null>(null);
  const [busy, setBusy] = useState(false);
  if (list.error && !list.data) return <p className="err" role="alert">Can&apos;t load the refunds to send back: {list.error}</p>;
  if (!list.data?.length) return null;

  const act = async (d: Due) => {
    setBusy(true);
    const url = `/api/outlets/${outletId}/orders/${d.orderId}/refunds`;
    try {
      if (d.todo === "Confirm") { await call(`${url}/${d.refundId}/sent`, { method: "POST" }); toast.show(`Order #${d.number}: the customer now sees the money as returned`); }
      else {
        const r = await call<{ status: string; instruction: string }>(url, { method: "POST", body: JSON.stringify({ amount: d.amount, reason: WHY[d.why] }) });
        toast.show(r.instruction, r.status === "Failed");
      }
      setOpen(null); onChanged();
    } catch (e) { toast.fail(e); } finally { setBusy(false); list.reload(); }
  };

  return (
    <section className="o-card" style={{ marginBottom: 14 }}>
      <div className="o-card-head"><div><h2>Refunds to send back</h2><p>These customers paid and are waiting for their money. Send it within 7 days.</p></div></div>
      <div className="o-list">
        {list.data.map(d => (
          <div key={`${d.orderId}-${d.refundId}`} className={`o-item${d.overdue || d.daysLeft <= 2 ? " urgent" : ""}`} style={{ flexWrap: "wrap" }}>
            <div style={{ flexBasis: 200 }}>
              <b>#{d.number} · {money2(d.amount, d.currency)} by {d.method}</b>
              <small>{WHY[d.why]} {when(d.since)}{d.name ? ` · ${d.name}` : ""}{d.phone && <> · <a href={`tel:${d.phone}`} style={{ color: "inherit" }}>{d.phone}</a></>}</small>
              {d.error && <small className="err" style={{ display: "block" }}>Last try failed: {d.error}</small>}
            </div>
            <Pill tone={d.overdue || d.daysLeft <= 2 ? "bad" : "warn"}>{left(d)}</Pill>
            <button type="button" className="o-btn small" onClick={() => setOpen(d)}>{d.todo === "Confirm" ? "I've sent it" : "Refund"}</button>
          </div>
        ))}
      </div>
      {open && (
        <Sheet title={open.todo === "Confirm" ? `Order #${open.number}: money sent?` : `Refund order #${open.number}`} onClose={() => setOpen(null)}>
          <p>{open.todo === "Confirm"
            ? <>Confirm only after you have sent or handed over <b>{money2(open.amount, open.currency)}</b> by {open.method}. The customer will then see that their money was returned.</>
            : <>This refunds <b>{money2(open.amount, open.currency)}</b> by {open.method}. If the app can&apos;t send it for you, it tells you what to do next, and the order stays on this list until you confirm.</>}</p>
          <div className="o-head-actions">
            <button type="button" className="o-btn primary" disabled={busy} onClick={() => act(open)}><Icon name={open.todo === "Confirm" ? "Check" : "Undo2"} size={16} />{busy ? "Saving…" : open.todo === "Confirm" ? "Yes, I've sent it" : `Refund ${money2(open.amount, open.currency)}`}</button>
            <button type="button" className="o-btn" onClick={() => setOpen(null)}>Not yet</button>
          </div>
        </Sheet>
      )}
    </section>
  );
}
