"use client";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Entry = { id: number; at: string; userId: number | null; user: string | null; role: string | null; outletId: number | null; outlet: string | null;
  action: string; method: string; path: string; status: number; note: string | null; ip: string | null };
type Page = { entries: Entry[]; next: number | null };
type Outlet = { id: number; name: string };

const outcome = (s: number) => (s < 300 ? "Done" : s === 403 ? "Refused" : s === 409 ? "Conflict" : s < 500 ? "Invalid" : "Error");

/** Every change made through the apps, and every attempt that was refused. Entries can't be edited or deleted. */
export default function AuditPage() {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [outletId, setOutletId] = useState("");
  const [action, setAction] = useState("");
  const [refused, setRefused] = useState(false);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [rows, setRows] = useState<Entry[]>([]);
  const [next, setNext] = useState<number | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const query = useCallback((before?: number) => {
    const p = new URLSearchParams();
    if (outletId) p.set("outletId", outletId);
    if (action.trim()) p.set("action", action.trim());
    if (refused) p.set("refused", "true");
    if (from) p.set("from", from);
    if (to) p.set("to", to);
    if (before) p.set("before", String(before));
    return call<Page>(`/api/audit?${p}`);
  }, [outletId, action, refused, from, to]);

  useEffect(() => { call<Outlet[]>("/api/outlets").then(setOutlets).catch(fail); }, []);
  useEffect(() => {
    const t = setTimeout(() => query().then(p => { setRows(p.entries); setNext(p.next); setMsg(null); }).catch(fail), 250);
    return () => clearTimeout(t);
  }, [query]);
  const more = () => next && query(next).then(p => { setRows(r => [...r, ...p.entries]); setNext(p.next); }).catch(fail);

  return (
    <>
      <PageHead title="Audit log" sub="Every change made in the apps, by whom and where."
        help={<>Every change made in the apps, by whom and where, including attempts that were refused. Passwords and codes are never recorded. Entries can&apos;t be edited or deleted.</>} />
      <div className="filters">
        <label>Outlet<select value={outletId} onChange={e => setOutletId(e.target.value)}>
          <option value="">All</option>{outlets.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></label>
        <label>Action<input value={action} onChange={e => setAction(e.target.value)} placeholder="refund, cancelled…" style={{ width: 180 }} /></label>
        <label>From<input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>To<input type="date" value={to} onChange={e => setTo(e.target.value)} /></label>
        <label style={{ display: "flex", alignItems: "center", gap: 6 }}>
          <input type="checkbox" checked={refused} onChange={e => setRefused(e.target.checked)} style={{ width: 20, minHeight: 20 }} />Refused only</label>
      </div>
      {msg && <p className="err">{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>When</th><th>Who</th><th>Outlet</th><th>Action</th><th>Detail</th><th>Result</th></tr></thead>
          <tbody>
            {rows.length === 0 && <tr><td colSpan={6} className="sub">Nothing matches.</td></tr>}
            {rows.map(e => (
              <tr key={e.id}>
                <td style={{ whiteSpace: "nowrap" }}>{new Date(e.at).toLocaleString([], { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" })}</td>
                <td>{e.user ?? "—"}<br /><small className="sub">{e.role}</small></td>
                <td>{e.outlet ?? "Head office"}</td>
                <td>{e.action}</td>
                <td>{e.note}</td>
                <td><span className="pill" style={e.status >= 400 ? { color: "var(--bad)" } : undefined}>{outcome(e.status)}</span></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {next && <p><button onClick={more}>Show older</button></p>}
    </>
  );
}
