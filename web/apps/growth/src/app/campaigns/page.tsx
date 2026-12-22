"use client";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { DraftButton } from "@ng/ui/assistant";

type Campaign = { id: number; name: string; text: string; countryCode: string | null; outletId: number | null; outlet: string | null; minPoints: number; awayDays: number | null;
  bonusPoints: number; status: string; createdAt: string; sentAt: string | null; recipients: number; delivered: number; failed: number; pending: number };
type Preview = { members: number; optedIn: number; reachable: number; noGateway: number; sample: string };
type Outlet = { id: number; name: string; countryCode: string };
const blank = { name: "", text: "Hi {name}, ", countryCode: "", outletId: "", minPoints: "0", awayDays: "", bonusPoints: "0" };

/** Offer texts to loyalty members who said yes at the till, sent free through each outlet's own SMS gateway phone. */
export default function CampaignsPage() {
  const [list, setList] = useState<Campaign[]>([]);
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [form, setForm] = useState(blank);
  const [preview, setPreview] = useState<Record<number, Preview>>({});
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => { call<Campaign[]>("/api/campaigns").then(setList).catch(fail); }, []);
  useEffect(load, [load]);
  useEffect(() => { call<Outlet[]>("/api/outlets").then(setOutlets).catch(fail); }, []);

  async function create() {
    try {
      await call("/api/campaigns", { method: "POST", body: JSON.stringify({ name: form.name, text: form.text, countryCode: form.countryCode || null,
        outletId: form.outletId ? +form.outletId : null, minPoints: +form.minPoints || 0, awayDays: form.awayDays ? +form.awayDays : null, bonusPoints: +form.bonusPoints || 0 }) });
      setForm(blank); setMsg(null); load();
    } catch (e) { fail(e); }
  }
  const look = (id: number) => call<Preview>(`/api/campaigns/${id}/preview`).then(p => setPreview(x => ({ ...x, [id]: p }))).catch(fail);
  const send = (id: number) => call(`/api/campaigns/${id}/send`, { method: "POST" }).then(load).catch(fail);
  const remove = (id: number) => call(`/api/campaigns/${id}`, { method: "DELETE" }).then(load).catch(fail);
  const set = (k: keyof typeof blank) => (e: { target: { value: string } }) => setForm({ ...form, [k]: e.target.value });

  return (
    <>
      <PageHead title="Campaigns" sub="Text offers to members who said yes to them."
        help={<>Texts go only to members who said yes to offers at the till, from the outlet they last ate at, and each one ends with a stop link.
        Use {"{name}"} and {"{points}"} in the text. In India, bulk promotional SMS from an ordinary SIM can break TRAI&apos;s DLT rules, so check before sending large campaigns there.</>} />
      <section className="card-lite">
        <h2 style={{ marginTop: 0 }}>New campaign</h2>
        <div className="filters">
          <label>Name<input style={{ width: 220 }} value={form.name} onChange={set("name")} placeholder="Winter thali week" /></label>
          <label>Country<select value={form.countryCode} onChange={set("countryCode")}><option value="">Both</option><option value="NP">Nepal</option><option value="IN">India</option></select></label>
          <label>Outlet<select value={form.outletId} onChange={set("outletId")}><option value="">Any</option>{outlets.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></label>
          <label>Min points<input value={form.minPoints} onChange={set("minPoints")} inputMode="numeric" /></label>
          <label>Away at least (days)<input value={form.awayDays} onChange={set("awayDays")} inputMode="numeric" placeholder="any" /></label>
          <label>Bonus points<input value={form.bonusPoints} onChange={set("bonusPoints")} inputMode="numeric" /></label>
        </div>
        <label style={{ display: "grid", gap: 4, fontSize: 14, color: "var(--mute)" }}>Text ({form.text.length}/300)
          <textarea value={form.text} onChange={set("text")} maxLength={300} rows={3} style={{ font: "inherit", padding: 10, border: "1px solid var(--line)", borderRadius: 10, background: "var(--bg)", color: "var(--ink)" }} />
        </label>
        <DraftButton kind="Campaign" notes={[form.name, form.text].filter(Boolean).join(": ")} onText={text => setForm(f => ({ ...f, text }))} />
        <p><button className="primary" disabled={!form.name.trim() || !form.text.trim()} onClick={create}>Save as draft</button></p>
      </section>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll"><table>
        <thead><tr><th>Campaign</th><th>Who</th><th>Status</th><th /></tr></thead>
        <tbody>{list.map(c => (
          <tr key={c.id}>
            <td><b>{c.name}</b><div className="sub" style={{ margin: 0, fontSize: 14 }}>{c.text}</div>
              {preview[c.id] && <div style={{ fontSize: 14, marginTop: 6 }}>Reaches {preview[c.id].reachable} of {preview[c.id].members} members ({preview[c.id].optedIn} said yes
                {preview[c.id].noGateway ? `, ${preview[c.id].noGateway} at outlets without an SMS phone` : ""}).<br />Sample: <i>{preview[c.id].sample}</i></div>}</td>
            <td style={{ fontSize: 14 }}>{c.outlet ?? (c.countryCode === "NP" ? "Nepal" : c.countryCode === "IN" ? "India" : "All")}
              {c.minPoints > 0 && <div>{c.minPoints}+ points</div>}{c.awayDays && <div>away {c.awayDays}+ days</div>}{c.bonusPoints > 0 && <div>+{c.bonusPoints} bonus points</div>}</td>
            <td><span className="pill">{c.status}</span>{c.status !== "Draft" && <div style={{ fontSize: 14 }}>{c.delivered} sent{c.failed ? `, ${c.failed} failed` : ""}{c.pending ? `, ${c.pending} waiting` : ""}</div>}</td>
            <td style={{ whiteSpace: "nowrap" }}>{c.status === "Draft" && <>
              <button className="linkish" onClick={() => look(c.id)}>Preview</button>{" "}
              <button className="primary" disabled={!preview[c.id]?.reachable} onClick={() => send(c.id)}>Send</button>{" "}
              <button className="linkish" onClick={() => remove(c.id)}>Delete</button></>}</td>
          </tr>
        ))}</tbody>
      </table></div>
    </>
  );
}
