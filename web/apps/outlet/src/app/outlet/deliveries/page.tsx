"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, minsAgo, money, PageHead, Pill, Sheet, time, Toggle, useLoad, useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Delivery = { id: number; orderId: number; orderNumber: number; orderStatus: string; items: string; total: number; currency: string; paymentMethod: string;
  zone: string | null; customerName: string | null; phone: string; address: string; note: string | null; status: string; riderId: number | null; riderName: string | null;
  cashToCollect: number; cashCollected: number | null; cashHandedIn: boolean; promisedMinutes: number; createdAt: string; assignedAt: string | null;
  pickedUpAt: string | null; finishedAt: string | null; failReason: string | null; awayMeters: number | null; awayReason: string | null; trackingCode: string | null; autoAssigned: boolean; tip: number };
type Rider = { userId: number; name: string; active: number; deliveredToday: number; cashHeld: number; seenAt: string | null; onDuty: boolean; stars: number | null };
type Settings = { onlineOrdering: boolean; autoAssign: boolean };

const STAGES = [
  { key: "Waiting", label: "Needs a rider", tone: "warn" as const },
  { key: "Assigned", label: "Rider on the way to pick up", tone: "info" as const },
  { key: "OnTheWay", label: "Out for delivery", tone: "info" as const },
];

/** Delivery orders from the till and the website, the outlet's own riders, and cash riders bring back. */
export default function DeliveriesPage() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const jobs = useLoad<Delivery[]>(id ? `/api/outlets/${id}/deliveries` : null, 15_000);
  const riders = useLoad<Rider[]>(id ? `/api/outlets/${id}/riders` : null, 30_000);
  const settings = useLoad<Settings>(id && scope.manager ? `/api/outlets/${id}/pos/settings` : null);
  const toast = useToast();
  const [assign, setAssign] = useState<Delivery | null>(null);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  if (!jobs.data) return jobs.error ? <p className="err">{jobs.error}</p> : <Loading what="Loading deliveries" />;

  const list = jobs.data;
  const done = list.filter(j => j.status === "Delivered" || j.status === "Failed");
  const late = list.filter(j => !j.finishedAt && minsAgo(j.createdAt) > j.promisedMinutes).length;
  const cur = list[0]?.currency ?? (scope.outlet?.countryCode === "IN" ? "INR" : "NPR");
  const set = (path: string, body: object, label: string) => call(`/api/outlets/${id}/${path}`, { method: "PUT", body: JSON.stringify(body) })
    .then(() => { toast.show(label); settings.reload(); }).catch(toast.fail);
  const auto = () => call(`/api/outlets/${id}/deliveries/auto-assign`, { method: "POST" }).then(() => { toast.show("Riders given their deliveries"); jobs.reload(); }).catch(toast.fail);
  const cashIn = (r: Rider) => call(`/api/outlets/${id}/riders/${r.userId}/cash-in`, { method: "POST" })
    .then(() => { toast.show(`${r.name}'s cash taken in`); riders.reload(); jobs.reload(); }).catch(toast.fail);

  return (
    <>
      <PageHead title="Deliveries" sub="Delivery orders from the till and the website, your riders, and the cash they bring back.">
        {list.some(j => j.status === "Waiting") && <button type="button" className="o-btn primary" onClick={auto}><Icon name="Bike" size={16} />Give to free riders</button>}
      </PageHead>
      <div className="o-kpis">
        {STAGES.map(s => <div key={s.key}><span>{s.label}</span><b>{list.filter(j => j.status === s.key).length}</b></div>)}
        <div className={late ? "bad" : ""}><span>Running late</span><b>{late}</b><small>past the promised time</small></div>
        <div className="good"><span>Delivered today</span><b>{done.filter(j => j.status === "Delivered").length}</b><small>{done.filter(j => j.status === "Failed").length} failed</small></div>
      </div>
      <div className="o-grid split">
        <section className="o-card">
          <div className="o-card-head"><h2>Orders</h2><p>Newest at the bottom. Refreshes by itself.</p></div>
          {list.length === 0 ? <Empty icon="Bike" title="No deliveries today yet">Delivery orders from the till and website show here.</Empty> : (
            <div className="o-list">
              {[...list].sort((a, b) => Number(!!a.finishedAt) - Number(!!b.finishedAt)).map(j => {
                const stage = STAGES.find(s => s.key === j.status);
                const lateBy = !j.finishedAt ? minsAgo(j.createdAt) - j.promisedMinutes : 0;
                return (
                  <div key={j.id} className={`o-item o-job${lateBy > 0 ? " urgent" : ""}`}>
                    <span className="o-avatar">#{String(j.orderNumber).slice(-3)}</span>
                    <div>
                      <b>{j.customerName ?? "Customer"} · {money(j.total + j.tip, j.currency)} {j.cashToCollect > 0 ? "cash to collect" : `paid by ${j.paymentMethod}`}</b>
                      <small>{j.items}</small>
                      <small>{j.address}{j.zone ? ` · ${j.zone}` : ""} · {j.phone}</small>
                      <small>Ordered {time(j.createdAt)} · {j.riderName ? `rider ${j.riderName}` : "no rider yet"} · kitchen: {j.orderStatus}{lateBy > 0 ? ` · ${lateBy} min late` : ""}{j.failReason ? ` · ${j.failReason}` : ""}</small>
                      {j.awayReason && <small style={{ color: "var(--bad)" }}>Marked delivered {j.awayMeters !== null ? `${j.awayMeters} m from the address` : "without checking the place"}: {j.awayReason}</small>}
                    </div>
                    <div className="o-head-actions">
                      {stage ? <Pill tone={stage.tone}>{stage.label}</Pill> : <Pill tone={j.status === "Delivered" ? "ok" : "bad"}>{j.status}</Pill>}
                      {!j.finishedAt && j.status !== "OnTheWay" && <button type="button" className="o-btn small" onClick={() => setAssign(j)}>{j.riderId ? "Change rider" : "Give to a rider"}</button>}
                      <a className="o-btn small" href={`tel:${j.phone}`}><Icon name="Phone" size={14} />Call</a>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </section>
        <div className="o-grid">
          <section className="o-card">
            <div className="o-card-head"><h2>Riders</h2></div>
            {!riders.data ? <Loading /> : riders.data.length === 0 ? <Empty icon="Bike" title="No riders yet">Add a sign-in with the Rider role under Staff.</Empty> : (
              <div className="o-list">
                {riders.data.map(r => (
                  <div key={r.userId} className="o-item">
                    <span className="o-avatar">{r.name.split(" ").map(w => w[0]).slice(0, 2).join("")}</span>
                    <div><b>{r.name}</b><small>{r.onDuty ? "On duty" : "Off duty"} · {r.active} now · {r.deliveredToday} done today{r.stars ? ` · ${r.stars.toFixed(1)}★` : ""}</small>
                      {r.cashHeld > 0 && <small style={{ color: "var(--warn)" }}>Holding {money(r.cashHeld, cur)} cash</small>}</div>
                    {scope.manager && r.cashHeld > 0 && <button type="button" className="o-btn small" onClick={() => cashIn(r)}>Take cash in</button>}
                  </div>
                ))}
              </div>
            )}
          </section>
          {settings.data && (
            <section className="o-card">
              <Toggle on={settings.data.onlineOrdering} label="Website orders open" help="Pause when the kitchen or riders can't keep up." onChange={on => set("online-ordering", { open: on }, on ? "Website orders open" : "Website orders paused")} />
              <Toggle on={settings.data.autoAssign} label="Assign riders automatically" help="Up to 2 orders per rider at once." onChange={on => set("dispatch", { on }, on ? "Automatic assignment on" : "Automatic assignment off")} />
            </section>
          )}
        </div>
      </div>
      {assign && id && (
        <Sheet title={`Order #${assign.orderNumber}: choose a rider`} onClose={() => setAssign(null)}>
          <div className="o-list">
            {(riders.data ?? []).filter(r => r.onDuty).map(r => (
              <button key={r.userId} type="button" className="o-item" style={{ font: "inherit", textAlign: "left", cursor: "pointer" }}
                onClick={() => call(`/api/outlets/${id}/deliveries/${assign.id}/assign`, { method: "POST", body: JSON.stringify({ riderId: r.userId }) })
                  .then(() => { toast.show(`Given to ${r.name}`); setAssign(null); jobs.reload(); riders.reload(); }).catch(toast.fail)}>
                <div><b>{r.name}</b><small>{r.active} deliveries now</small></div><Icon name="ChevronRight" />
              </button>
            ))}
            {(riders.data ?? []).filter(r => r.onDuty).length === 0 && <Empty icon="Bike" title="No rider is on duty">Riders go on duty in the staff app.</Empty>}
          </div>
        </Sheet>
      )}
      {toast.node}
    </>
  );
}
