"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { DraftButton } from "@ng/ui/assistant";

type Notice = { id: number; title: string; body: string; for: string; urgent: boolean; showUntil: string | null; from: string; at: string; readBy: number; managers: number };
type Outlet = { id: number; name: string; countryCode: string };

/** Notices to outlet managers: they see them on the outlet site with a bell, and mark them read. */
export default function NoticesPage() {
  const [list, setList] = useState<Notice[] | null>(null);
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [form, setForm] = useState({ title: "", body: "", to: "", urgent: false, showUntil: "" });
  const [msg, setMsg] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);
  const load = useCallback(() => { call<Notice[]>("/api/notices").then(setList).catch(fail); }, [fail]);
  useEffect(() => { load(); call<Outlet[]>("/api/outlets").then(setOutlets).catch(fail); }, [load, fail]);

  const send = (e: FormEvent) => {
    e.preventDefault();
    setMsg(null);
    const to = form.to;
    call("/api/notices", { method: "POST", body: JSON.stringify({ title: form.title, body: form.body, urgent: form.urgent, showUntil: form.showUntil || null,
      countryCode: to === "NP" || to === "IN" ? to : null, outletId: /^\d+$/.test(to) ? Number(to) : null }) })
      .then(() => { setOk("Sent. Managers see it on their outlet site now."); setForm({ title: "", body: "", to: "", urgent: false, showUntil: "" }); load(); }).catch(fail);
  };
  const remove = (n: Notice) => call(`/api/notices/${n.id}`, { method: "DELETE" }).then(load).catch(fail);

  return (
    <>
      <PageHead title="Notices to outlets" sub="Messages for outlet managers, shown on their site."
        help={<>Tell outlet managers about price changes, hygiene reminders or holiday plans. They see a bell on their site and mark each notice read.</>} />
      {msg && <p className="err">{msg}</p>}
      {ok && <p className="notice">{ok}</p>}
      <form className="card" onSubmit={send} style={{ display: "grid", gap: 10, maxWidth: 720 }}>
        <label>Title <input value={form.title} onChange={e => setForm({ ...form, title: e.target.value })} maxLength={120} required /></label>
        <label>Message <textarea rows={4} value={form.body} onChange={e => setForm({ ...form, body: e.target.value })} maxLength={2000} required /></label>
        <DraftButton kind="Notice" notes={[form.title, form.body].filter(Boolean).join(": ")} onText={body => setForm(f => ({ ...f, body }))} />
        <div style={{ display: "flex", gap: 10, flexWrap: "wrap", alignItems: "end" }}>
          <label>Send to <select value={form.to} onChange={e => setForm({ ...form, to: e.target.value })}>
            <option value="">All outlets</option><option value="NP">Nepal outlets</option><option value="IN">India outlets</option>
            {outlets.map(o => <option key={o.id} value={o.id}>{o.name} only</option>)}
          </select></label>
          <label>Show until (optional) <input type="date" value={form.showUntil} onChange={e => setForm({ ...form, showUntil: e.target.value })} /></label>
          <label style={{ display: "flex", gap: 6, alignItems: "center" }}><input type="checkbox" checked={form.urgent} onChange={e => setForm({ ...form, urgent: e.target.checked })} /> Urgent</label>
          <button type="submit" className="pri">Send notice</button>
        </div>
      </form>
      <div className="scroll">
        <table>
          <thead><tr><th>Notice</th><th>To</th><th>Sent</th><th>Read by managers</th><th /></tr></thead>
          <tbody>
            {list?.length === 0 && <tr><td colSpan={5} className="sub">No notices sent yet.</td></tr>}
            {list?.map(n => (
              <tr key={n.id}>
                <td><b>{n.title}</b>{n.urgent && <span className="pill" style={{ marginLeft: 6, color: "var(--bad)" }}>Urgent</span>}<br /><small className="sub">{n.body.slice(0, 120)}{n.body.length > 120 ? "…" : ""}</small></td>
                <td>{n.for}{n.showUntil ? <><br /><small className="sub">until {n.showUntil}</small></> : null}</td>
                <td>{new Date(n.at).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" })}<br /><small className="sub">{n.from}</small></td>
                <td>{n.readBy} of {n.managers}</td>
                <td><button type="button" className="linkish" onClick={() => remove(n)}>Remove</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
