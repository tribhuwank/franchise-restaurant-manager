"use client";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Item = { id: number; outletId: number; name: string; kind: string; make: string | null; model: string | null; serialNumber: string | null; installedOn: string | null;
  warrantyUntil: string | null; inWarranty: boolean; serviceEveryDays: number | null; lastServicedOn: string | null; nextServiceDue: string | null; daysToService: number | null;
  serviceContact: string | null; status: string; notes: string | null; openJobId: number | null };
type Job = { id: number; equipmentId: number; equipment: string; outletId: number; outlet: string; kind: string; description: string; urgent: boolean; status: string;
  reportedAt: string; reportedBy: string | null; fixedAt: string | null; fixedBy: string | null; fixNote: string | null; vendor: string | null; cost: number | null;
  paidWith: string | null; currency: string; hoursDown: number };
type Row = { outletId: number; outlet: string; items: number; broken: number; serviceDue: number; openJobs: number; spendThisMonth: number; currency: string };
type Overview = { outlets: Row[]; open: Job[]; due: Item[]; spendThisMonthInr: number; broken: number };
type OutletView = { items: Item[]; open: Job[]; recent: Job[]; broken: number; serviceDue: number; spendThisMonth: number; currency: string };

const KINDS = ["Fridge", "Freezer", "Oven", "Fryer", "Gas range", "Grill", "Dishwasher", "Coffee machine", "Air conditioner", "Exhaust hood", "Generator", "Water filter", "Till and printer", "Other"];
const money = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 0 })}`;
const when = (s: string) => new Date(s).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
const blank = { id: 0, name: "", kind: "Fridge", make: "", model: "", serialNumber: "", installedOn: "", warrantyUntil: "", serviceEveryDays: "", lastServicedOn: "", serviceContact: "", notes: "", retired: false };
type Form = typeof blank;
const down = (h: number) => (h < 48 ? `${h} h` : `${Math.round(h / 24)} days`);

/** Equipment across outlets: what is broken now, what needs a service, and what repairs cost. */
export default function EquipmentPage() {
  const [ov, setOv] = useState<Overview | null>(null);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [v, setV] = useState<OutletView | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [done, setDone] = useState<{ kind: "fix" | "service"; id: number; label: string } | null>(null);
  const [work, setWork] = useState({ note: "", vendor: "", cost: "", paidWith: "Cash" });
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const load = useCallback(() => call<Overview>("/api/equipment").then(o => { setOv(o); setOutletId(cur => cur ?? o.outlets[0]?.outletId ?? null); }).catch(fail), []);
  const loadOutlet = useCallback(() => { if (outletId !== null) call<OutletView>(`/api/outlets/${outletId}/equipment`).then(setV).catch(fail); }, [outletId]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { loadOutlet(); }, [loadOutlet]);

  async function act(path: string, body: unknown, ok: string, method = "POST") {
    setMsg(null);
    try { await call(path, { method, body: body === undefined ? undefined : JSON.stringify(body) }); setMsg(ok); load(); loadOutlet(); return true; }
    catch (e) { fail(e); return false; }
  }
  function saveItem() {
    if (!form || outletId === null) return;
    const body = { name: form.name, kind: form.kind, make: form.make || null, model: form.model || null, serialNumber: form.serialNumber || null, installedOn: form.installedOn || null,
      warrantyUntil: form.warrantyUntil || null, serviceEveryDays: form.serviceEveryDays ? Number(form.serviceEveryDays) : null, lastServicedOn: form.lastServicedOn || null,
      serviceContact: form.serviceContact || null, notes: form.notes || null, retired: form.retired };
    act(form.id ? `/api/outlets/${outletId}/equipment/${form.id}` : `/api/outlets/${outletId}/equipment`, body, "Saved.", form.id ? "PUT" : "POST").then(ok => ok && setForm(null));
  }
  function saveWork() {
    if (!done || outletId === null) return;
    const cost = Number(work.cost) || null;
    const body = { note: work.note || null, vendor: work.vendor || null, cost, paidWith: cost ? work.paidWith : null };
    const path = done.kind === "fix" ? `/api/outlets/${outletId}/equipment/jobs/${done.id}/fix` : `/api/outlets/${outletId}/equipment/${done.id}/service`;
    act(path, body, done.kind === "fix" ? "Marked fixed." : "Service logged.").then(ok => { if (ok) { setDone(null); setWork({ note: "", vendor: "", cost: "", paidWith: "Cash" }); } });
  }
  const edit = (i: Item) => setForm({ id: i.id, name: i.name, kind: i.kind, make: i.make ?? "", model: i.model ?? "", serialNumber: i.serialNumber ?? "", installedOn: i.installedOn ?? "",
    warrantyUntil: i.warrantyUntil ?? "", serviceEveryDays: i.serviceEveryDays ? String(i.serviceEveryDays) : "", lastServicedOn: i.lastServicedOn ?? "", serviceContact: i.serviceContact ?? "",
    notes: i.notes ?? "", retired: i.status === "Retired" });
  const set = (k: keyof Form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => form && setForm({ ...form, [k]: e.target.value });
  const row = ov?.outlets.find(o => o.outletId === outletId);

  return (
    <>
      <PageHead title="Equipment" sub="Machines, breakdowns and services due."
        help={<>Each outlet&apos;s fridges, ovens, fryers and other machines, with warranty and service schedule. Staff report breakdowns from the phone (Rota tab); the manager or head office marks them fixed with the cost, which is booked to 6300 Repairs and maintenance in the outlet&apos;s books.</>} />
      {ov && <div className="kpis">
        <div><b className={ov.broken ? "err" : ""}>{ov.broken}</b><span>Broken now</span></div>
        <div><b>{ov.open.length}</b><span>Open problems</span></div>
        <div><b>{ov.due.length}</b><span>Service due within 7 days</span></div>
        <div><b>{money(ov.spendThisMonthInr, "INR")}</b><span>Repairs and services this month</span></div>
      </div>}

      {ov && ov.open.length > 0 && <>
        <h2>Problems to fix</h2>
        <div className="scroll"><table>
          <thead><tr><th>Outlet</th><th>Equipment</th><th>Problem</th><th>Reported</th><th className="num">Down for</th></tr></thead>
          <tbody>{ov.open.map(j => <tr key={j.id}>
            <td>{j.outlet}</td><td><b>{j.equipment}</b></td><td>{j.urgent ? <span className="err">Urgent · </span> : null}{j.description}</td>
            <td>{when(j.reportedAt)}{j.reportedBy ? ` · ${j.reportedBy}` : ""}</td><td className={`num ${j.urgent && j.hoursDown > 24 ? "err" : ""}`}>{down(j.hoursDown)}</td>
          </tr>)}</tbody>
        </table></div>
      </>}

      <h2>Outlets</h2>
      <div className="chips" style={{ marginBottom: 14 }}>
        {ov?.outlets.map(o => <button key={o.outletId} className={`chip ${o.outletId === outletId ? "on" : ""}`} onClick={() => { setOutletId(o.outletId); setForm(null); setDone(null); }}>
          {o.outlet} · {o.items} items{o.broken ? ` · ${o.broken} broken` : ""}{o.serviceDue ? ` · ${o.serviceDue} due` : ""}</button>)}
      </div>
      {msg && <p role="status">{msg}</p>}
      {v && row && <>
        <p className="sub" style={{ marginBottom: 10 }}>Spent this month at {row.outlet}: {money(v.spendThisMonth, v.currency)}</p>
        {v.items.length === 0 && <p><button onClick={() => act(`/api/outlets/${outletId}/equipment/starter`, undefined, "Starter list added.")}>Add a starter list</button> <span className="sub">Chiller, freezer, gas range, fryer, oven, dishwasher, hood, water filter, till. Service intervals are placeholders: use the makers&apos; manuals.</span></p>}
        <div className="scroll"><table>
          <thead><tr><th>Equipment</th><th>Status</th><th>Next service</th><th>Warranty</th><th>Service contact</th><th /></tr></thead>
          <tbody>{v.items.map(i => <tr key={i.id} style={{ opacity: i.status === "Retired" ? 0.5 : 1 }}>
            <td><b>{i.name}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{[i.kind, i.make, i.model].filter(Boolean).join(" · ")}</div></td>
            <td><span className={`pill ${i.status === "Broken" ? "bad" : i.status === "Retired" ? "muted" : ""}`}>{i.status}</span></td>
            <td className={i.daysToService !== null && i.daysToService < 0 ? "err" : ""}>{i.nextServiceDue ?? "–"}{i.daysToService !== null && <div className="sub" style={{ margin: 0, fontSize: 13 }}>
              {i.daysToService < 0 ? `${-i.daysToService} days overdue` : `in ${i.daysToService} days`}</div>}</td>
            <td>{i.warrantyUntil ? (i.inWarranty ? `Until ${i.warrantyUntil}` : "Ended") : "–"}</td>
            <td>{i.serviceContact ?? "–"}</td>
            <td style={{ whiteSpace: "nowrap" }}>
              {i.openJobId && <button className="linkish" onClick={() => setDone({ kind: "fix", id: i.openJobId!, label: `Fixed: ${i.name}` })}>Mark fixed</button>}{" "}
              {i.status !== "Retired" && <button className="linkish" onClick={() => setDone({ kind: "service", id: i.id, label: `Service: ${i.name}` })}>Log service</button>}{" "}
              <button className="linkish" onClick={() => edit(i)}>Edit</button></td>
          </tr>)}</tbody>
        </table></div>
        {!form && <p><button onClick={() => setForm(blank)}>Add equipment</button></p>}

        {done && <div className="card" style={{ maxWidth: 820 }}>
          <h3 style={{ marginTop: 0 }}>{done.label}</h3>
          <div className="filters">
            <label style={{ flex: "1 1 240px" }}>What was done<input value={work.note} onChange={e => setWork({ ...work, note: e.target.value })} /></label>
            <label>Who did it<input value={work.vendor} onChange={e => setWork({ ...work, vendor: e.target.value })} /></label>
            <label>Cost ({v.currency})<input inputMode="decimal" value={work.cost} onChange={e => setWork({ ...work, cost: e.target.value })} style={{ width: 110 }} /></label>
            <label>Paid<select value={work.paidWith} onChange={e => setWork({ ...work, paidWith: e.target.value })}>
              <option value="Cash">Cash</option><option value="Bank">Bank</option><option value="Owed">Not paid yet</option></select></label>
          </div>
          <button onClick={saveWork}>Save</button> <button className="linkish" onClick={() => setDone(null)}>Cancel</button>
        </div>}

        {form && <div className="card" style={{ maxWidth: 820 }}>
          <h3 style={{ marginTop: 0 }}>{form.id ? `Edit ${form.name}` : "Add equipment"}</h3>
          <div className="filters">
            <label>Name<input value={form.name} onChange={set("name")} /></label>
            <label>Kind<select value={form.kind} onChange={set("kind")}>{KINDS.map(k => <option key={k}>{k}</option>)}</select></label>
            <label>Make<input value={form.make} onChange={set("make")} /></label>
            <label>Model<input value={form.model} onChange={set("model")} /></label>
            <label>Serial number<input value={form.serialNumber} onChange={set("serialNumber")} /></label>
            <label>Installed<input type="date" value={form.installedOn} onChange={set("installedOn")} /></label>
            <label>Warranty until<input type="date" value={form.warrantyUntil} onChange={set("warrantyUntil")} /></label>
            <label>Service every (days)<input inputMode="numeric" value={form.serviceEveryDays} onChange={set("serviceEveryDays")} style={{ width: 100 }} /></label>
            <label>Last serviced<input type="date" value={form.lastServicedOn} onChange={set("lastServicedOn")} /></label>
            <label style={{ flex: "1 1 240px" }}>Service contact<input value={form.serviceContact} onChange={set("serviceContact")} placeholder="Name and phone" /></label>
            <label style={{ flex: "1 1 240px" }}>Notes<input value={form.notes} onChange={set("notes")} /></label>
          </div>
          {form.id ? <p><label><input type="checkbox" checked={form.retired} onChange={e => setForm({ ...form, retired: e.target.checked })} style={{ width: "auto" }} /> Retired (no longer used)</label></p> : null}
          <button onClick={saveItem}>Save</button> <button className="linkish" onClick={() => setForm(null)}>Cancel</button>
        </div>}

        {v.recent.length > 0 && <>
          <h3>Recent repairs and services</h3>
          <div className="scroll"><table>
            <thead><tr><th>Done</th><th>Equipment</th><th>What</th><th>By</th><th className="num">Cost</th></tr></thead>
            <tbody>{v.recent.map(j => <tr key={j.id}>
              <td>{j.fixedAt ? when(j.fixedAt) : ""}</td><td>{j.equipment}</td>
              <td>{j.kind === "Service" ? "Service" : `Repair: ${j.description}`}{j.fixNote ? <div className="sub" style={{ margin: 0, fontSize: 13 }}>{j.fixNote}</div> : null}</td>
              <td>{j.vendor ?? j.fixedBy ?? "–"}</td><td className="num">{j.cost ? money(j.cost, j.currency) : "Free"}{j.paidWith === "Owed" ? <div className="sub" style={{ margin: 0, fontSize: 13 }}>not paid yet</div> : null}</td>
            </tr>)}</tbody>
          </table></div>
        </>}
      </>}
    </>
  );
}
