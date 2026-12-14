"use client";
import QRCode from "qrcode";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { dayLabel, Empty, Loading, money, PageHead, Pill, Sheet, Tabs, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Item = { id: number; name: string; kind: string; make: string | null; model: string | null; serialNumber: string | null; installedOn: string | null;
  warrantyUntil: string | null; inWarranty: boolean; serviceEveryDays: number | null; lastServicedOn: string | null; nextServiceDue: string | null;
  daysToService: number | null; serviceContact: string | null; status: string; notes: string | null; openJobId: number | null };
type Job = { id: number; equipmentId: number; equipment: string; kind: string; description: string; urgent: boolean; status: string; reportedAt: string;
  reportedBy: string | null; fixedAt: string | null; fixedBy: string | null; fixNote: string | null; vendor: string | null; cost: number | null; paidWith: string | null; hoursDown: number };
type View = { items: Item[]; open: Job[]; recent: Job[]; broken: number; serviceDue: number; spendThisMonth: number; currency: string };
type Sticker = { id: number; token: string; svg?: string };

const TABS = ["Equipment", "Service plan", "Repairs"] as const;
const KINDS = ["Fridge", "Freezer", "Oven", "Fryer", "Gas range", "Grill", "Dishwasher", "Coffee machine", "Air conditioner", "Exhaust hood", "Generator", "Water filter", "Till and printer", "Other"];
const d = (iso: string | null) => iso ? dayLabel(iso + "T00:00:00") : "–";
const dueText = (n: number | null) => n == null ? "No schedule" : n < 0 ? `${-n} day${n === -1 ? "" : "s"} overdue` : n === 0 ? "Due today" : `In ${n} day${n === 1 ? "" : "s"}`;

/** Equipment and assets: preventive service plan, breakdowns and repair costs, and QR stickers staff scan to report a fault. */
export default function MaintenancePage() {
  const { outletId: id } = useOutletScope();
  const view = useLoad<View>(id ? `/api/outlets/${id}/equipment` : null, 60000);
  const toast = useToast();
  const [tab, setTab] = useState<(typeof TABS)[number]>("Equipment");
  const [fix, setFix] = useState<Job | null>(null);
  const [service, setService] = useState<Item | null>(null);
  const [edit, setEdit] = useState<Item | "new" | null>(null);
  const [report, setReport] = useState<Item | null>(null);
  const [stickers, setStickers] = useState<Sticker[] | null>(null);
  const v = view.data;
  if (!id || !v) return view.error ? <Empty icon="TriangleAlert" title="Maintenance didn't load">{view.error}</Empty> : <Loading />;
  const cur = v.currency;
  const done = (msg: string) => { setFix(null); setService(null); setEdit(null); setReport(null); view.reload(); toast.show(msg); };
  const starter = () => call(`/api/outlets/${id}/equipment/starter`, { method: "POST" }).then(() => done("Starter list added. Edit the service intervals to match the manuals.")).catch(toast.fail);
  const printStickers = async () => {
    try {
      const list = await call<Sticker[]>(`/api/outlets/${id}/equipment/qr-all`, { method: "POST" });
      setStickers(await Promise.all(list.map(async s => ({ ...s, svg: await QRCode.toString(`${location.origin}/breakdown/${s.token}`, { type: "svg", margin: 1, errorCorrectionLevel: "M", color: { dark: "#3b1a08", light: "#ffffff" } }) }))));
    } catch (e) { toast.fail(e); }
  };
  const plan = v.items.filter(i => i.status !== "Retired" && i.daysToService != null).sort((a, b) => a.daysToService! - b.daysToService!);

  if (stickers) return (
    <div className="qr-sheet">
      <div className="qr-actions no-print"><button type="button" className="o-btn" onClick={() => setStickers(null)}><Icon name="ArrowLeft" size={18} />Back</button>
        <button type="button" className="o-btn primary" onClick={() => window.print()}><Icon name="Printer" size={18} />Print stickers</button>
        <span className="sub">Stick one on each machine. Anyone can scan it to report a fault; you get a push.</span></div>
      <div className="qr-grid">{stickers.map(s => { const it = v.items.find(i => i.id === s.id); return (
        <div key={s.id} className="qr-tag"><div dangerouslySetInnerHTML={{ __html: s.svg ?? "" }} /><b>{it?.name}</b><small>Broken? Scan to report</small></div>); })}</div>
    </div>);

  return (
    <>
      <PageHead title="Maintenance" sub="Keep machines on a service plan, log every repair with its cost, and let staff report a fault by scanning the sticker on the machine.">
        <button type="button" className="o-btn" onClick={printStickers}><Icon name="QrCode" size={18} />QR stickers</button>
        <button type="button" className="o-btn primary" onClick={() => setEdit("new")}><Icon name="Plus" size={18} />Add equipment</button>
      </PageHead>
      <div className="o-kpis">
        <div className={v.broken ? "bad" : "good"}><span>Broken now</span><b>{v.broken}</b><small>{v.open.filter(j => j.urgent).length} urgent</small></div>
        <div className={v.serviceDue ? "bad" : ""}><span>Service due</span><b>{v.serviceDue}</b><small>within 7 days or overdue</small></div>
        <div><span>Machines</span><b>{v.items.filter(i => i.status !== "Retired").length}</b><small>{v.items.filter(i => i.inWarranty).length} in warranty</small></div>
        <div><span>Repairs this month</span><b>{money(v.spendThisMonth, cur)}</b><small>booked to repairs and maintenance</small></div>
      </div>
      {v.open.length > 0 && <section className="o-card"><div className="o-card-head"><h2>Waiting for repair</h2></div>
        <div className="o-list">{v.open.map(j => (
          <div key={j.id} className={`o-item${j.urgent ? " urgent" : ""}`}><Icon name="Wrench" />
            <div><b>{j.equipment}: {j.description}</b><small>{j.urgent ? "Urgent · " : ""}reported {when(j.reportedAt)}{j.reportedBy ? ` by ${j.reportedBy}` : ""} · down {j.hoursDown} h</small></div>
            <button type="button" className="o-btn primary small" onClick={() => setFix(j)}>Mark fixed</button></div>))}</div></section>}
      <Tabs tabs={TABS} value={tab} onChange={setTab} label="Maintenance" counts={{ "Service plan": v.serviceDue }} />
      {tab === "Equipment" && (v.items.length === 0 ? <Empty icon="Wrench" title="No equipment listed">
          <button type="button" className="o-btn primary" onClick={starter}>Add a starter list</button></Empty> :
        <section className="o-card"><div className="o-scroll"><table className="o-table">
          <thead><tr><th>Machine</th><th>Status</th><th>Warranty</th><th>Next service</th><th>Service contact</th><th></th></tr></thead>
          <tbody>{v.items.map(i => (
            <tr key={i.id}>
              <td><b>{i.name}</b><small>{i.kind}{i.make ? ` · ${i.make}` : ""}{i.model ? ` ${i.model}` : ""}{i.serialNumber ? ` · SN ${i.serialNumber}` : ""}</small></td>
              <td><Pill tone={i.status === "Working" ? "ok" : i.status === "Broken" ? "bad" : "mute"}>{i.status}</Pill></td>
              <td>{i.warrantyUntil ? <>{i.inWarranty ? "Until" : "Ended"} {d(i.warrantyUntil)}</> : "–"}</td>
              <td className={i.daysToService != null && i.daysToService < 0 ? "bad" : ""}>{d(i.nextServiceDue)}<small>{dueText(i.daysToService)}</small></td>
              <td>{i.serviceContact ?? "–"}</td>
              <td className="num">
                {i.status !== "Retired" && !i.openJobId && <button type="button" className="o-btn small" onClick={() => setReport(i)}>Report fault</button>}
                <button type="button" className="o-btn small" onClick={() => setEdit(i)}>Edit</button></td>
            </tr>))}</tbody></table></div></section>)}
      {tab === "Service plan" && (plan.length === 0 ? <Empty icon="CalendarDays" title="No service schedules">Set &quot;service every&quot; days on each machine.</Empty> :
        <section className="o-card"><div className="o-card-head"><h2>Preventive service plan</h2><p>Soonest first. Log a service when it is done and the next date moves on.</p></div>
          <div className="o-list">{plan.map(i => (
            <div key={i.id} className={`o-item${i.daysToService! < 0 ? " urgent" : ""}`}><Icon name="CalendarDays" />
              <div><b>{i.name}</b><small>{dueText(i.daysToService)} · every {i.serviceEveryDays} days · last {d(i.lastServicedOn)}{i.serviceContact ? ` · ${i.serviceContact}` : ""}</small></div>
              <button type="button" className="o-btn small" onClick={() => setService(i)}>Log service</button></div>))}</div></section>)}
      {tab === "Repairs" && (v.recent.length === 0 ? <Empty icon="Wrench" title="No repairs or services yet" /> :
        <section className="o-card"><div className="o-scroll"><table className="o-table">
          <thead><tr><th>Done</th><th>Machine</th><th>Job</th><th>Vendor</th><th className="num">Cost</th><th>Paid</th></tr></thead>
          <tbody>{v.recent.map(j => <tr key={j.id}><td>{j.fixedAt ? when(j.fixedAt) : "–"}</td><td><b>{j.equipment}</b></td>
            <td>{j.kind === "Service" ? "Routine service" : j.description}{j.fixNote && <small>{j.fixNote}</small>}</td><td>{j.vendor ?? "–"}</td>
            <td className="num">{j.cost == null ? "–" : money(j.cost, cur)}</td><td>{j.paidWith === "Owed" ? "Not paid yet" : j.paidWith ?? "–"}</td></tr>)}</tbody></table></div></section>)}

      {fix && <CostSheet title={`Fixed: ${fix.equipment}`} cta="Mark fixed" cur={cur} onClose={() => setFix(null)}
        send={b => call(`/api/outlets/${id}/equipment/jobs/${fix.id}/fix`, { method: "POST", body: JSON.stringify(b) }).then(() => done("Marked fixed"))} />}
      {service && <CostSheet title={`Service: ${service.name}`} cta="Log service" cur={cur} onClose={() => setService(null)}
        send={b => call(`/api/outlets/${id}/equipment/${service.id}/service`, { method: "POST", body: JSON.stringify(b) }).then(() => done("Service logged"))} />}
      {report && <ReportSheet item={report} outletId={id} onClose={() => setReport(null)} onDone={() => done("Fault reported")} />}
      {edit && <EditSheet item={edit === "new" ? null : edit} outletId={id} onClose={() => setEdit(null)} onDone={() => done("Saved")} />}
      {toast.node}
    </>
  );
}

function CostSheet({ title, cta, cur, onClose, send }: { title: string; cta: string; cur: string; onClose: () => void; send: (b: object) => Promise<unknown> }) {
  const [f, setF] = useState({ note: "", vendor: "", cost: "", paidWith: "Cash" });
  const [err, setErr] = useState<string | null>(null);
  const go = () => send({ note: f.note, vendor: f.vendor, cost: f.cost === "" ? null : Number(f.cost), paidWith: f.paidWith }).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={title} onClose={onClose}>
      <div className="o-form">
        <label>What was done<input value={f.note} maxLength={500} onChange={e => setF({ ...f, note: e.target.value })} placeholder="Replaced thermostat" /></label>
        <label>Vendor or technician<input value={f.vendor} maxLength={80} onChange={e => setF({ ...f, vendor: e.target.value })} /></label>
        <label>Cost in {cur} (leave empty if free or under warranty)<input inputMode="decimal" value={f.cost} onChange={e => setF({ ...f, cost: e.target.value })} /></label>
        {f.cost !== "" && Number(f.cost) > 0 && <label>Paid with<select value={f.paidWith} onChange={e => setF({ ...f, paidWith: e.target.value })}>
          <option value="Cash">Cash from the till</option><option value="Bank">Bank</option><option value="Owed">Not paid yet</option></select></label>}
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={go}><Icon name="Check" size={18} />{cta}</button>
      </div>
    </Sheet>
  );
}

function ReportSheet({ item, outletId, onClose, onDone }: { item: Item; outletId: number; onClose: () => void; onDone: () => void }) {
  const [f, setF] = useState({ description: "", urgent: false });
  const [err, setErr] = useState<string | null>(null);
  const go = () => call(`/api/outlets/${outletId}/equipment/${item.id}/report`, { method: "POST", body: JSON.stringify(f) }).then(onDone).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={`Report a fault: ${item.name}`} onClose={onClose}>
      <div className="o-form">
        <label>What&apos;s wrong<input value={f.description} maxLength={500} onChange={e => setF({ ...f, description: e.target.value })} /></label>
        <label className="o-check"><input type="checkbox" checked={f.urgent} onChange={e => setF({ ...f, urgent: e.target.checked })} />Urgent: food safety, gas, or the kitchen can&apos;t work</label>
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={go}><Icon name="Wrench" size={18} />Report</button>
      </div>
    </Sheet>
  );
}

function EditSheet({ item, outletId, onClose, onDone }: { item: Item | null; outletId: number; onClose: () => void; onDone: () => void }) {
  const [f, setF] = useState({ name: item?.name ?? "", kind: item?.kind ?? "Fridge", make: item?.make ?? "", model: item?.model ?? "", serialNumber: item?.serialNumber ?? "",
    installedOn: item?.installedOn ?? "", warrantyUntil: item?.warrantyUntil ?? "", serviceEveryDays: item?.serviceEveryDays?.toString() ?? "", lastServicedOn: item?.lastServicedOn ?? "",
    serviceContact: item?.serviceContact ?? "", notes: item?.notes ?? "", retired: item?.status === "Retired" });
  const [err, setErr] = useState<string | null>(null);
  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setF({ ...f, [k]: e.target.value });
  const go = () => call(`/api/outlets/${outletId}/equipment${item ? `/${item.id}` : ""}`, { method: item ? "PUT" : "POST", body: JSON.stringify({ ...f,
    installedOn: f.installedOn || null, warrantyUntil: f.warrantyUntil || null, lastServicedOn: f.lastServicedOn || null,
    serviceEveryDays: f.serviceEveryDays === "" ? null : Number(f.serviceEveryDays) }) }).then(onDone).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={item ? `Edit ${item.name}` : "Add equipment"} onClose={onClose}>
      <div className="o-form">
        <label>Name<input value={f.name} maxLength={80} onChange={set("name")} placeholder="Tandoor" /></label>
        <label>Kind<select value={f.kind} onChange={set("kind")}>{KINDS.map(k => <option key={k}>{k}</option>)}</select></label>
        <div className="o-grid" style={{ gridTemplateColumns: "1fr 1fr", gap: 12 }}>
          <label>Make<input value={f.make} maxLength={60} onChange={set("make")} /></label>
          <label>Model<input value={f.model} maxLength={60} onChange={set("model")} /></label>
          <label>Serial number<input value={f.serialNumber} maxLength={60} onChange={set("serialNumber")} /></label>
          <label>Installed on<input type="date" value={f.installedOn} onChange={set("installedOn")} /></label>
          <label>Warranty until<input type="date" value={f.warrantyUntil} onChange={set("warrantyUntil")} /></label>
          <label>Service every (days)<input inputMode="numeric" value={f.serviceEveryDays} onChange={set("serviceEveryDays")} placeholder="90" /></label>
          <label>Last serviced<input type="date" value={f.lastServicedOn} onChange={set("lastServicedOn")} /></label>
          <label>Service contact<input value={f.serviceContact} maxLength={120} onChange={set("serviceContact")} placeholder="Name and phone" /></label>
        </div>
        {item && <label className="o-check"><input type="checkbox" checked={f.retired} onChange={e => setF({ ...f, retired: e.target.checked })} />Retired (no longer in use)</label>}
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={go}><Icon name="Check" size={18} />Save</button>
      </div>
    </Sheet>
  );
}
