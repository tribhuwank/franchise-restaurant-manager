"use client";
import Link from "@ng/ui/link";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { complaintNotes, DraftButton } from "@ng/ui/assistant";

type Note = { id: number; public: boolean; fromCustomer: boolean; author: string | null; text: string; at: string };
type Complaint = { id: number; code: string; outletId: number; outlet: string; orderId: number | null; orderNumber: number | null; name: string; phone: string | null;
  channel: string; category: string; details: string; urgent: boolean; status: string; assignedToUserId: number | null; assignedTo: string | null; createdAt: string;
  dueAt: string; overdue: boolean; hoursOpen: number; firstReplyAt: string | null; resolvedAt: string | null; resolvedBy: string | null; resolution: string | null;
  remedy: string | null; remedyAmount: number | null; currency: string; giftCardCode: string | null; satisfied: boolean | null; reopened: number; hasWallet: boolean; notes: Note[] };
type Row = { outletId: number; outlet: string; open: number; overdue: number; received: number; resolved: number; avgHoursToResolve: number | null;
  onTimePercent: number | null; satisfiedPercent: number | null; goodwillInr: number };
type Overview = { outlets: Row[]; byCategory: { category: string; count: number }[]; items: Complaint[]; open: number; overdue: number; received: number;
  onTimePercent: number | null; satisfiedPercent: number | null; avgHoursToResolve: number | null; goodwillInr: number; days: number };
type Staff = { id: number; name: string; role: string };

const LABEL: Record<string, string> = { Open: "New", InProgress: "Working on it", Resolved: "Fixed, waiting on customer", Closed: "Closed" };
const REMEDY: Record<string, string> = { None: "Nothing", Apology: "Apology", Replacement: "Replacement", Refund: "Refund", WalletCredit: "Wallet credit", GiftCard: "Gift card" };
const money = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
const when = (s: string) => new Date(s).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
const pct = (v: number | null) => v === null ? "–" : `${v}%`;
const hrs = (h: number) => h < 48 ? `${h} h` : `${Math.round(h / 24)} days`;

/** Complaints desk for head office: every outlet's complaints, how fast they are put right, and what was given back. */
export default function ComplaintsPage() {
  const [ov, setOv] = useState<Overview | null>(null);
  const [days, setDays] = useState(30);
  const [filter, setFilter] = useState("open");
  const [id, setId] = useState<number | null>(null);
  const [staff, setStaff] = useState<Staff[]>([]);
  const [reply, setReply] = useState({ text: "", public: true });
  const [fix, setFix] = useState({ resolution: "", remedy: "Apology", amount: "" });
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const c = ov?.items.find(x => x.id === id) ?? null;
  const open = useCallback((x: Complaint) => {
    setId(x.id);
    setReply({ text: "", public: true });
    setFix({ resolution: "", remedy: "Apology", amount: "" });
    call<{ staff: Staff[] }>(`/api/outlets/${x.outletId}/complaints`).then(r => setStaff(r.staff)).catch(fail);
  }, []);
  const load = useCallback((keep?: number) => call<Overview>(`/api/complaints?days=${days}`).then(v => {
    setOv(v);
    const pick = v.items.find(x => x.id === keep) ?? v.items[0];
    if (pick) open(pick);
  }).catch(fail), [open, days]);
  useEffect(() => { load(); }, [load]);

  async function act(path: string, body: unknown, done: string) {
    setMsg(null);
    try { await call(path, { method: "POST", body: JSON.stringify(body) }); setMsg(done); await load(id ?? undefined); } catch (e) { fail(e); }
  }
  const live = (x: Complaint) => x.status === "Open" || x.status === "InProgress";
  const shown = (ov?.items ?? []).filter(x => filter === "all" ? true : filter === "open" ? live(x) : filter === "overdue" ? live(x) && x.overdue
    : filter === "unhappy" ? x.satisfied === false || x.reopened > 0 : x.status === filter);
  const base = c ? `/api/outlets/${c.outletId}/complaints/${c.id}` : "";
  const money3 = ["Refund", "WalletCredit", "GiftCard"].includes(fix.remedy);
  const maxCat = Math.max(1, ...(ov?.byCategory ?? []).map(b => b.count));

  return (
    <>
      <PageHead title="Complaints" sub="What went wrong, who is fixing it and by when."
        help={<>From the website (/help, and the &ldquo;Something wrong?&rdquo; link on every order), logged at the till or from a call, and opened automatically for 1 or 2 star ratings. Target times and how much a manager can give back without head office are set on <Link href="/settings">Settings</Link>. Wallet credit and gift cards given back are booked to 6130 Complaint goodwill.</>} />
      {ov && <div className="kpis">
        <div><b className={ov.open ? "" : ""}>{ov.open}</b><span>Open now</span></div>
        <div><b className={ov.overdue ? "err" : ""}>{ov.overdue}</b><span>Past target</span></div>
        <div><b>{pct(ov.onTimePercent)}</b><span>Fixed on time ({ov.days} days)</span></div>
        <div><b>{pct(ov.satisfiedPercent)}</b><span>Customers happy with the fix</span></div>
        <div><b>{money(ov.goodwillInr, "INR")}</b><span>Goodwill given</span></div>
      </div>}
      {ov && <div className="two">
        <div className="scroll"><table>
          <thead><tr><th>Outlet</th><th className="num">Open</th><th className="num">Late</th><th className="num">Received</th><th className="num">Avg to fix</th><th className="num">On time</th><th className="num">Happy</th></tr></thead>
          <tbody>{ov.outlets.map(r => <tr key={r.outletId}><td>{r.outlet}</td><td className="num">{r.open}</td><td className={`num ${r.overdue ? "err" : ""}`}>{r.overdue}</td>
            <td className="num">{r.received}</td><td className="num">{r.avgHoursToResolve === null ? "–" : `${r.avgHoursToResolve} h`}</td><td className="num">{pct(r.onTimePercent)}</td><td className="num">{pct(r.satisfiedPercent)}</td></tr>)}</tbody>
        </table></div>
        <div className="card-lite">
          <b>What they are about ({ov.days} days)</b>
          {ov.byCategory.length === 0 && <p className="sub">No complaints.</p>}
          {ov.byCategory.map(b => <div key={b.category} className="bar-row"><span>{b.category}</span><i style={{ width: `${(b.count / maxCat) * 100}%` }} /><b>{b.count}</b></div>)}
        </div>
      </div>}
      <div className="filters" style={{ alignItems: "center" }}>
        <div className="chips">
          {[["open", "Open"], ["overdue", "Past target"], ["Resolved", "Waiting on customer"], ["unhappy", "Unhappy"], ["all", "All"]].map(([k, t]) =>
            <button key={k} className={`chip ${filter === k ? "on" : ""}`} onClick={() => setFilter(k)}>{t}</button>)}
        </div>
        <label>Period<select value={days} onChange={e => setDays(Number(e.target.value))}>{[7, 30, 90, 365].map(d => <option key={d} value={d}>{d} days</option>)}</select></label>
      </div>
      {msg && <p role="status">{msg}</p>}
      <div className="split">
        <div className="scroll"><table>
          <thead><tr><th>Complaint</th><th>Outlet</th><th>Status</th><th className="num">Open for</th></tr></thead>
          <tbody>
            {shown.length === 0 && <tr><td colSpan={4} className="sub">Nothing here.</td></tr>}
            {shown.map(x => <tr key={x.id} className={`pick ${x.id === id ? "on" : ""}`} onClick={() => open(x)}>
              <td><b>{x.urgent ? "⚠️ " : ""}{x.category}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{x.name} · {x.channel}{x.orderNumber ? ` · #${x.orderNumber}` : ""}</div></td>
              <td>{x.outlet}</td>
              <td><span className={`pill ${live(x) && x.overdue ? "bad" : x.status === "Closed" ? "muted" : ""}`}>{live(x) && x.overdue ? "Past target" : LABEL[x.status]}</span></td>
              <td className="num">{hrs(x.hoursOpen)}</td>
            </tr>)}
          </tbody>
        </table></div>

        {c && <div className="card lead">
          <div style={{ display: "flex", justifyContent: "space-between", gap: 12 }}>
            <div><h2 style={{ margin: 0 }}>{c.urgent ? "⚠️ " : ""}{c.category}</h2>
              <div className="sub" style={{ margin: 0 }}>{c.name}{c.phone ? ` · ${c.phone}` : ""} · {c.outlet} · {c.channel}{c.orderNumber ? ` · bill #${c.orderNumber}` : ""}</div></div>
            <span className={`pill ${live(c) && c.overdue ? "bad" : ""}`} style={{ alignSelf: "flex-start" }}>{live(c) && c.overdue ? "Past target" : LABEL[c.status]}</span>
          </div>
          <p className="sub" style={{ margin: "8px 0" }}>Received {when(c.createdAt)} · fix by {when(c.dueAt)}{c.firstReplyAt ? ` · first reply ${when(c.firstReplyAt)}` : " · no reply yet"}{c.reopened ? ` · reopened ${c.reopened}×` : ""}</p>
          <p className="sub" style={{ margin: 0 }}>Customer link: <a href={`/help/${c.code}`} target="_blank" rel="noreferrer">/help/{c.code}</a></p>

          <div className="timeline" style={{ marginTop: 12 }}>
            <div><small>{c.name} · {when(c.createdAt)}</small><p>{c.details}</p></div>
            {c.notes.map(n => <div key={n.id} className={n.public ? "" : "internal"}><small>{n.author ?? "Staff"} · {when(n.at)}{n.public ? (n.fromCustomer ? "" : " · sent to customer") : " · staff only"}</small><p>{n.text}</p></div>)}
          </div>

          {c.status !== "Closed" && <>
            <label className="sub" style={{ margin: "10px 0 0", display: "grid" }}>Reply<textarea rows={2} value={reply.text} onChange={e => setReply({ ...reply, text: e.target.value })} /></label>
            <DraftButton key={c.id} kind="ComplaintReply" notes={complaintNotes(c, reply.text)} onText={text => setReply(r => ({ ...r, text }))} />
            <div style={{ display: "flex", gap: 10, alignItems: "center", marginTop: 6 }}>
              <div className="chips" style={{ margin: 0 }}>
                <button className={`chip ${reply.public ? "on" : ""}`} onClick={() => setReply({ ...reply, public: true })}>To customer (texted)</button>
                <button className={`chip ${!reply.public ? "on" : ""}`} onClick={() => setReply({ ...reply, public: false })}>Staff note</button>
              </div>
              <button className="pri" disabled={!reply.text.trim()} onClick={() => act(`${base}/notes`, reply, reply.public ? "Reply sent." : "Note saved.")}>Send</button>
            </div>
          </>}

          {live(c) && <div className="filters">
            <label>Who&apos;s on it<select value={c.assignedToUserId ?? ""} onChange={e => act(`${base}/assign`, { userId: e.target.value ? Number(e.target.value) : null }, "Assigned.")}>
              <option value="">Nobody yet</option>{staff.map(s => <option key={s.id} value={s.id}>{s.name} ({s.role})</option>)}</select></label>
          </div>}

          {live(c) && <div className="card-lite" style={{ display: "grid", gap: 8 }}>
            <b>Put it right</b>
            <textarea rows={2} placeholder="What did you do? The customer sees this." value={fix.resolution} onChange={e => setFix({ ...fix, resolution: e.target.value })} />
            <div className="chips" style={{ margin: 0 }}>
              {Object.entries(REMEDY).filter(([k]) => k !== "WalletCredit" || c.phone).map(([k, t]) =>
                <button key={k} className={`chip ${fix.remedy === k ? "on" : ""}`} onClick={() => setFix({ ...fix, remedy: k })}>{t}</button>)}
            </div>
            {money3 && <label className="sub" style={{ margin: 0 }}>Amount ({c.currency}){fix.remedy === "Refund" ? ": do the refund itself from the till's refund screen" : ""}
              <input inputMode="decimal" value={fix.amount} onChange={e => setFix({ ...fix, amount: e.target.value })} style={{ width: 140 }} /></label>}
            <div><button className="pri" disabled={!fix.resolution.trim()} onClick={() => act(`${base}/resolve`, { resolution: fix.resolution, remedy: fix.remedy, amount: money3 ? Number(fix.amount) || null : null },
              "Resolved. The customer has been texted to say if they're happy.")}>Mark resolved</button></div>
          </div>}

          {c.resolution && <div className="card-lite">
            <b>Fix</b> <span className="sub">by {c.resolvedBy ?? "staff"}{c.resolvedAt ? `, ${when(c.resolvedAt)}` : ""}</span>
            <p style={{ margin: "4px 0" }}>{c.resolution}</p>
            {c.remedy && <div className="sum"><span>{REMEDY[c.remedy]}{c.giftCardCode ? ` · card ${c.giftCardCode}` : ""}</span><b>{c.remedyAmount ? money(c.remedyAmount, c.currency) : ""}</b></div>}
            <div className="sum"><span>Customer happy?</span><b>{c.satisfied === null ? "Not answered yet" : c.satisfied ? "👍 Yes" : "👎 No"}</b></div>
          </div>}
        </div>}
      </div>
    </>
  );
}
