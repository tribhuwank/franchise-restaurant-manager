"use client";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Sheet } from "@ng/ui/outlet-kit";
import { JOBS, roleLabel, type Job } from "@ng/ui/outlet-pages";
import { OutletPicker, useOutletScope } from "@ng/ui/outlet-scope";

type Staff = { id: number; name: string; role: string; hourlyRate: number; currency: string; clockedIn: boolean; since: string | null;
  monthlySalary: number | null; inContributions: boolean; userId: number | null; joinedOn: string | null; leftOn: string | null };
type Attendance = { status: string; clockIn: string | null; clockOut: string | null; lateMinutes: number | null; workedHours: number | null };
type RotaShift = { id: number; staffId: number; staffName: string; date: string; start: string; end: string; breakMinutes: number; hours: number;
  note: string | null; published: boolean; attendance: Attendance };
type Rota = { weekStart: string; weekEnd: string; currency: string; shifts: RotaShift[]; staff: { id: number; name: string; role: string; hours: number; cost: number | null; warnings: string[] }[];
  hours: number; labourCost: number | null; lastWeekSales: number | null; labourShare: number | null; unpublished: number; warnings: string[] };
type Clock = { id: number; clockIn: string; clockOut: string | null; hours: number | null; source: string; located: boolean; editNote: string | null };
type User = { id: number; username: string; displayName: string; role: string; outletId: number | null; active: boolean; mustChangePassword: boolean; phone: string | null };

const TABS = ["Team", "Rota", "Attendance", "Sign-ins"] as const;
type Tab = (typeof TABS)[number];
const ROLES = ["Manager", "ShiftLead", "Cook", "Cashier", "Server", "Rider"];
/** Jobs on the rota and payroll. What someone may open is the role of their sign-in. */
const ROLE_LABEL: Record<string, string> = { ShiftLead: "Shift lead" };
const ATT: Record<string, { label: string; tone: string }> = {
  Upcoming: { label: "Upcoming", tone: "" }, OnShift: { label: "On shift", tone: "info" }, OnTime: { label: "On time", tone: "ok" },
  Late: { label: "Late", tone: "warn" }, NotIn: { label: "Not in yet", tone: "warn" }, NoShow: { label: "No show", tone: "bad" },
};
const sym = (cur: string) => (cur === "NPR" ? "Rs" : "₹");
const amount = (n: number, cur: string) => `${sym(cur)} ${Math.round(n).toLocaleString("en-IN")}`;
const time = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
const dateTime = (iso: string) => new Date(iso).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const day = (d: string) => new Date(d + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric" });
const addDays = (day: string, n: number) => { const d = new Date(day + "T00:00:00"); d.setDate(d.getDate() + n); return iso(d); };
/** A date-time input's value (local time) from a stored time, and back. */
const toInput = (s: string | null) => { if (!s) return ""; const d = new Date(s); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };
const fromInput = (v: string) => (v ? new Date(v).toISOString() : null);

/** An outlet's people: the team and their pay rates, the weekly rota with attendance, clock records, and staff sign-ins. */
export default function StaffPage() {
  const scope = useOutletScope();
  const { outletId } = scope;
  const [tab, setTab] = useState<Tab>("Team");
  const [msg, setMsg] = useState<string | null>(null);
  const fail = useCallback((e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); }, []);

  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  return (
    <div className="dash fo op">
      <div className="dash-head">
        <div>
          <OutletPicker scope={scope} title={scope.manager ? "Staff" : undefined} />
          <p className="sub">{scope.manager ? scope.outlet?.name : "Staff at one outlet"}. Pay rates in {scope.outlet?.currency ?? "the outlet's currency"}.</p>
        </div>
        <div className="seg compact" role="tablist" aria-label="Staff pages">
          {TABS.filter(t => scope.has("Staff") || t === "Team" || t === "Sign-ins").map(t => <button key={t} type="button" role="tab" aria-selected={tab === t} onClick={() => { setTab(t); setMsg(null); }}>{t}</button>)}
        </div>
      </div>
      {msg && <p className="err" role="alert">{msg}</p>}
      {outletId && tab === "Team" && <Team outletId={outletId} fail={fail} />}
      {outletId && tab === "Rota" && <RotaView outletId={outletId} fail={fail} />}
      {outletId && tab === "Attendance" && <Clocks outletId={outletId} fail={fail} />}
      {outletId && tab === "Sign-ins" && <SignIns outletId={outletId} manager={scope.manager} fail={fail} />}
    </div>
  );
}

type Props = { outletId: number; fail: (e: unknown) => void };

function useStaff(outletId: number, fail: (e: unknown) => void) {
  const [staff, setStaff] = useState<Staff[] | null>(null);
  const load = useCallback(() => { call<Staff[]>(`/api/outlets/${outletId}/staff`).then(setStaff).catch(fail); }, [outletId, fail]);
  useEffect(load, [load]);
  return { staff, load };
}

function Team({ outletId, fail }: Props) {
  const { staff, load } = useStaff(outletId, fail);
  const clocks = useOutletScope().has("Staff");
  const [users, setUsers] = useState<User[]>([]);
  const [edit, setEdit] = useState<Staff | null>(null);
  const [add, setAdd] = useState({ name: "", role: "Cashier", hourlyRate: "" });
  useEffect(() => { call<User[]>("/api/users").then(u => setUsers(u.filter(x => x.outletId === outletId))).catch(() => setUsers([])); }, [outletId]);

  const act = (path: string) => call(`/api/outlets/${outletId}/staff/${path}`, { method: "POST" }).then(load).catch(fail);
  async function create(e: FormEvent) {
    e.preventDefault();
    try {
      await call(`/api/outlets/${outletId}/staff`, { method: "POST", body: JSON.stringify({ name: add.name, role: add.role, hourlyRate: +add.hourlyRate || 0 }) });
      setAdd({ name: "", role: "Cashier", hourlyRate: "" }); load();
    } catch (err) { fail(err); }
  }
  async function save(e: FormEvent) {
    e.preventDefault();
    if (!edit) return;
    try {
      await call(`/api/outlets/${outletId}/staff/${edit.id}`, { method: "PUT", body: JSON.stringify({
        name: edit.name, role: edit.role, hourlyRate: +edit.hourlyRate || 0, monthlySalary: edit.monthlySalary ? +edit.monthlySalary : null,
        inContributions: edit.inContributions, userId: edit.userId }) });
      const was = staff?.find(s => s.id === edit.id);
      if (was && (was.joinedOn !== edit.joinedOn || was.leftOn !== edit.leftOn))
        await call(`/api/outlets/${outletId}/staff/${edit.id}/dates`, { method: "PUT", body: JSON.stringify({ joinedOn: edit.joinedOn, leftOn: edit.leftOn }) });
      setEdit(null); load();
    } catch (err) { fail(err); }
  }
  if (!staff) return <p className="sub">Loading…</p>;
  const today = iso(new Date());
  const left = staff.filter(s => s.leftOn && s.leftOn < today);
  const team = staff.filter(s => !left.includes(s));
  const on = staff.filter(s => s.clockedIn).length;
  const cur = staff[0]?.currency ?? "";

  return (
    <>
      <div className="fo-kpis">
        <section className="fo-kpi"><h2>Team</h2><b>{team.length}</b><span className="fo-delta">people who work here</span></section>
        {clocks && <section className="fo-kpi"><h2>On shift now</h2><b>{on}</b><span className="fo-delta">clocked in</span></section>}
        <section className="fo-kpi"><h2>Salaried</h2><b>{team.filter(s => s.monthlySalary).length}</b><span className="fo-delta">the rest are paid by the hour</span></section>
        <section className="fo-kpi"><h2>With a sign-in</h2><b>{team.filter(s => s.userId).length}</b><span className="fo-delta">{clocks ? "can clock in on their own phone" : "can use the app themselves"}</span></section>
      </div>
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">The team</h2></div>
        {team.length === 0 ? <p className="empty">No staff yet. Add the first person below.</p> : (
          <div className="table-wrap"><table className="plain fo-table">
            <thead><tr><th>Name</th><th>Pay</th><th>Sign-in</th>{clocks && <th>Now</th>}<th /></tr></thead>
            <tbody>{team.map(s => (
              <tr key={s.id}>
                <td><b>{s.name}</b><small>{ROLE_LABEL[s.role] ?? s.role}{s.joinedOn && s.joinedOn > today ? `, starts ${day(s.joinedOn)}` : ""}{s.leftOn ? `, last day ${day(s.leftOn)}` : ""}</small></td>
                <td className="nowrap">{s.monthlySalary ? `${amount(s.monthlySalary, s.currency)} a month` : `${amount(s.hourlyRate, s.currency)} an hour`}<small>{s.inContributions ? "Pays into the fund" : "Not in the fund"}</small></td>
                <td>{users.find(u => u.id === s.userId)?.username ?? <span className="muted">None</span>}</td>
                {clocks && <td>{s.clockedIn ? <span className="badge ok">In since {time(s.since!)}</span> : <span className="badge">Off</span>}</td>}
                <td className="num nowrap">
                  {clocks && <><button type="button" className="small" onClick={() => act(`${s.id}/${s.clockedIn ? "clock-out" : "clock-in"}`)}>{s.clockedIn ? "Clock out" : "Clock in"}</button>{" "}</>}
                  <button type="button" className="small" onClick={() => setEdit({ ...s })}>Edit</button>
                </td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
        {left.length > 0 && <details className="fo-foot"><summary>{left.length} {left.length === 1 ? "person" : "people"} who left</summary>
          <table className="plain fo-table"><tbody>{left.map(s => (
            <tr key={s.id}><td><b>{s.name}</b><small>{ROLE_LABEL[s.role] ?? s.role}, last day {day(s.leftOn!)}</small></td>
              <td className="num"><button type="button" className="small" onClick={() => setEdit({ ...s })}>Edit</button></td></tr>
          ))}</tbody></table></details>}
      </section>

      {edit && (
        <form className="panel op-form" onSubmit={save}>
          <h2 className="fo-cap">Edit {edit.name}</h2>
          <label>Name<input value={edit.name} onChange={e => setEdit({ ...edit, name: e.target.value })} required maxLength={80} /></label>
          <label>Job<select value={edit.role} onChange={e => setEdit({ ...edit, role: e.target.value })}>{ROLES.map(r => <option key={r} value={r}>{ROLE_LABEL[r] ?? r}</option>)}</select></label>
          <label>Hourly rate ({sym(edit.currency)})<input type="number" min={0} step="0.01" value={edit.hourlyRate} onChange={e => setEdit({ ...edit, hourlyRate: +e.target.value })} /></label>
          <label>Monthly salary ({sym(edit.currency)}, blank for hourly)<input type="number" min={0} step="1" value={edit.monthlySalary ?? ""} onChange={e => setEdit({ ...edit, monthlySalary: e.target.value ? +e.target.value : null })} /></label>
          <label>Sign-in<select value={edit.userId ?? ""} onChange={e => setEdit({ ...edit, userId: e.target.value ? +e.target.value : null })}>
            <option value="">None</option>{users.map(u => <option key={u.id} value={u.id}>{u.username} ({roleLabel(u.role)})</option>)}
          </select></label>
          <label>First day<input type="date" value={edit.joinedOn ?? ""} onChange={e => setEdit({ ...edit, joinedOn: e.target.value || null })} /></label>
          <label>Last day (only if they leave)<input type="date" min={edit.joinedOn ?? undefined} value={edit.leftOn ?? ""} onChange={e => setEdit({ ...edit, leftOn: e.target.value || null })} /></label>
          <label className="check"><input type="checkbox" checked={edit.inContributions} onChange={e => setEdit({ ...edit, inContributions: e.target.checked })} />Pays into the provident / social security fund</label>
          {edit.leftOn && <p className="fo-foot">They are paid up to that day, then come off the team, the rota and payroll.{edit.userId ? " Switch off their sign-in too, under Sign-ins." : ""}</p>}
          <div className="op-actions"><button type="submit" className="pri small">Save</button><button type="button" className="small" onClick={() => setEdit(null)}>Cancel</button></div>
        </form>
      )}

      <form className="panel op-form" onSubmit={create}>
        <h2 className="fo-cap">Add a person</h2>
        <label>Name<input value={add.name} onChange={e => setAdd({ ...add, name: e.target.value })} required maxLength={80} /></label>
        <label>Job<select value={add.role} onChange={e => setAdd({ ...add, role: e.target.value })}>{ROLES.map(r => <option key={r} value={r}>{ROLE_LABEL[r] ?? r}</option>)}</select></label>
        <label>Hourly rate{cur && ` (${sym(cur)})`}<input type="number" min={0} step="0.01" value={add.hourlyRate} onChange={e => setAdd({ ...add, hourlyRate: e.target.value })} required /></label>
        <div className="op-actions"><button type="submit" className="pri small"><Icon name="Users" size={16} />Add</button></div>
        <p className="fo-foot">Set a monthly salary, the fund and a sign-in with Edit after adding.</p>
      </form>
    </>
  );
}

function RotaView({ outletId, fail }: Props) {
  const [week, setWeek] = useState<string | null>(null);
  const [rota, setRota] = useState<Rota | null>(null);
  const [add, setAdd] = useState({ staffId: "", date: "", start: "09:00", end: "17:00", breakMinutes: "30" });
  const load = useCallback(() => {
    call<Rota>(`/api/outlets/${outletId}/rota${week ? `?week=${week}` : ""}`).then(r => { setRota(r); setAdd(a => ({ ...a, date: a.date || r.weekStart })); }).catch(fail);
  }, [outletId, week, fail]);
  useEffect(load, [load]);
  if (!rota) return <p className="sub">Loading…</p>;

  const days = Array.from({ length: 7 }, (_, i) => addDays(rota.weekStart, i));
  const post = (path: string, body: unknown) => call(`/api/outlets/${outletId}/rota/${path}`, { method: "POST", body: JSON.stringify(body) });
  async function addShift(e: FormEvent) {
    e.preventDefault();
    try { await post("shifts", { staffId: +add.staffId, date: add.date, start: add.start, end: add.end, breakMinutes: +add.breakMinutes || 0 }); load(); } catch (err) { fail(err); }
  }
  const remove = (id: number) => call(`/api/outlets/${outletId}/rota/shifts/${id}`, { method: "DELETE" }).then(load).catch(fail);

  return (
    <>
      <div className="op-bar">
        <button type="button" className="small" onClick={() => setWeek(addDays(rota.weekStart, -7))} aria-label="Week before">‹</button>
        <b>{new Date(rota.weekStart + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" })} to {new Date(rota.weekEnd + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" })}</b>
        <button type="button" className="small" onClick={() => setWeek(addDays(rota.weekStart, 7))} aria-label="Next week">›</button>
        <span className="fo-note">{rota.hours} hours{rota.labourCost !== null && <> · {amount(rota.labourCost, rota.currency)} labour</>}{rota.labourShare !== null && <> · {Math.round(rota.labourShare * 100)}% of last week&apos;s sales</>}</span>
        <span className="op-grow" />
        <button type="button" className="small" onClick={() => post("copy", { fromWeek: addDays(rota.weekStart, -7), toWeek: rota.weekStart }).then(load).catch(fail)}>Copy last week</button>
        <button type="button" className="pri small" disabled={!rota.unpublished} onClick={() => post("publish", { week: rota.weekStart }).then(load).catch(fail)}>Publish{rota.unpublished ? ` ${rota.unpublished}` : ""}</button>
      </div>
      {rota.warnings.length > 0 && <ul className="fo-work">{rota.warnings.map((w, i) => <li key={i} className="warn"><Icon name="TriangleAlert" size={16} /><span>{w}</span></li>)}</ul>}
      <div className="op-week">
        {days.map(day => {
          const list = rota.shifts.filter(s => s.date === day).sort((a, b) => a.start.localeCompare(b.start));
          return (
            <section key={day} className="panel">
              <h2 className="fo-cap">{new Date(day + "T00:00:00").toLocaleDateString("en-IN", { weekday: "short", day: "numeric" })}</h2>
              {list.length === 0 ? <p className="fo-foot">No shifts</p> : list.map(s => {
                const a = ATT[s.attendance.status] ?? { label: s.attendance.status, tone: "" };
                return (
                  <div key={s.id} className={`op-shift${s.published ? "" : " draft"}`}>
                    <b>{s.staffName}</b>
                    <span>{s.start.slice(0, 5)}–{s.end.slice(0, 5)}{s.breakMinutes ? ` · ${s.breakMinutes}m break` : ""}</span>
                    <span className="op-shift-foot">{s.published ? <span className={`badge ${a.tone}`}>{a.label}{s.attendance.lateMinutes ? ` ${s.attendance.lateMinutes}m` : ""}</span> : <span className="badge">Draft</span>}
                      <button type="button" className="linkish" onClick={() => remove(s.id)} aria-label={`Remove ${s.staffName}'s shift`}>Remove</button></span>
                  </div>
                );
              })}
            </section>
          );
        })}
      </div>
      <form className="panel op-form" onSubmit={addShift}>
        <h2 className="fo-cap">Add a shift</h2>
        <label>Person<select value={add.staffId} onChange={e => setAdd({ ...add, staffId: e.target.value })} required>
          <option value="">Pick…</option>{rota.staff.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <label>Day<select value={add.date} onChange={e => setAdd({ ...add, date: e.target.value })}>{days.map(d => <option key={d} value={d}>{new Date(d + "T00:00:00").toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "short" })}</option>)}</select></label>
        <label>Start<input type="time" value={add.start} onChange={e => setAdd({ ...add, start: e.target.value })} required /></label>
        <label>End<input type="time" value={add.end} onChange={e => setAdd({ ...add, end: e.target.value })} required /></label>
        <label>Break (minutes)<input type="number" min={0} step={5} value={add.breakMinutes} onChange={e => setAdd({ ...add, breakMinutes: e.target.value })} /></label>
        <div className="op-actions"><button type="submit" className="pri small">Add shift</button></div>
        <p className="fo-foot">New shifts are drafts until you publish the week. Staff then see them in the phone app.</p>
      </form>
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Hours this week</h2></div>
        <table className="plain fo-table"><tbody>{rota.staff.map(s => (
          <tr key={s.id}><td><b>{s.name}</b><small>{s.warnings.join(" · ") || (ROLE_LABEL[s.role] ?? s.role)}</small></td><td className="num">{s.hours} h</td><td className="num muted">{s.cost !== null ? amount(s.cost, rota.currency) : ""}</td></tr>
        ))}</tbody></table>
      </section>
    </>
  );
}

function Clocks({ outletId, fail }: Props) {
  const { staff } = useStaff(outletId, fail);
  const [staffId, setStaffId] = useState<number | null>(null);
  const [month, setMonth] = useState(() => iso(new Date()).slice(0, 7));
  const [rows, setRows] = useState<Clock[] | null>(null);
  const [edit, setEdit] = useState<{ id: number | null; clockIn: string; clockOut: string; note: string } | null>(null);
  const person = staffId ?? staff?.[0]?.id ?? null;
  const load = useCallback(() => {
    if (!person) return;
    call<Clock[]>(`/api/outlets/${outletId}/staff/${person}/clocks?month=${month}-01`).then(setRows).catch(fail);
  }, [outletId, person, month, fail]);
  useEffect(load, [load]);

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!edit || !person) return;
    const body = JSON.stringify({ clockIn: fromInput(edit.clockIn), clockOut: fromInput(edit.clockOut), note: edit.note });
    try {
      await call(edit.id ? `/api/outlets/${outletId}/staff/clocks/${edit.id}` : `/api/outlets/${outletId}/staff/${person}/clocks`, { method: edit.id ? "PUT" : "POST", body });
      setEdit(null); load();
    } catch (err) { fail(err); }
  }
  if (!staff) return <p className="sub">Loading…</p>;
  if (staff.length === 0) return <p className="empty">No staff yet.</p>;
  const total = (rows ?? []).reduce((a, r) => a + (r.hours ?? 0), 0);

  return (
    <>
      <div className="op-bar">
        <label>Person <select value={person ?? ""} onChange={e => setStaffId(+e.target.value)}>{staff.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label>
        <label>Month <input type="month" value={month} onChange={e => setMonth(e.target.value)} /></label>
        <span className="op-grow" />
        <button type="button" className="pri small" onClick={() => setEdit({ id: null, clockIn: "", clockOut: "", note: "" })}>Add a missed shift</button>
      </div>
      {edit && (
        <form className="panel op-form" onSubmit={save}>
          <h2 className="fo-cap">{edit.id ? "Correct a clock record" : "Add a missed shift"}</h2>
          <label>Clock in<input type="datetime-local" value={edit.clockIn} onChange={e => setEdit({ ...edit, clockIn: e.target.value })} required /></label>
          <label>Clock out<input type="datetime-local" value={edit.clockOut} onChange={e => setEdit({ ...edit, clockOut: e.target.value })} required={!edit.id} /></label>
          <label className="wide">Why<input value={edit.note} onChange={e => setEdit({ ...edit, note: e.target.value })} placeholder="For example: forgot to clock out" required minLength={3} maxLength={200} /></label>
          <div className="op-actions"><button type="submit" className="pri small">Save</button><button type="button" className="small" onClick={() => setEdit(null)}>Cancel</button></div>
        </form>
      )}
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Clock records</h2><span className="fo-note"><b>{Math.round(total * 10) / 10}</b> hours</span></div>
        {!rows ? <p className="sub">Loading…</p> : rows.length === 0 ? <p className="empty">No clock records this month.</p> : (
          <div className="table-wrap"><table className="plain fo-table">
            <thead><tr><th>In</th><th>Out</th><th className="num">Hours</th><th>How</th><th /></tr></thead>
            <tbody>{rows.map(r => (
              <tr key={r.id}>
                <td className="nowrap">{dateTime(r.clockIn)}</td>
                <td className="nowrap">{r.clockOut ? dateTime(r.clockOut) : <span className="badge ok">Still in</span>}</td>
                <td className="num">{r.hours ?? "—"}</td>
                <td>{r.source === "phone" ? "Own phone" : r.source === "fixed" ? "Corrected" : "By manager"}{r.editNote && <small>{r.editNote}</small>}</td>
                <td className="num"><button type="button" className="small" onClick={() => setEdit({ id: r.id, clockIn: toInput(r.clockIn), clockOut: toInput(r.clockOut), note: "" })}>Correct</button></td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
        <p className="fo-foot">Payroll works out pay from these records. A month that has been paid out can&apos;t be changed.</p>
      </section>
    </>
  );
}

/** The sign-in that fits a job on the rota, until the manager picks another. */
const ROLE_FOR_JOB: Record<string, Job> = { Server: "TableManager", ShiftLead: "Cashier", Manager: "Cashier", Cook: "Cook", Cashier: "Cashier", Rider: "Rider" };
/** Easy to read out: no letters or digits that look alike. They replace it the first time they sign in. */
const makePassword = () => { const set = "abcdefghjkmnpqrstuvwxyz23456789", n = crypto.getRandomValues(new Uint32Array(10)); return Array.from(n, x => set[x % set.length]).join(""); };
const makeUsername = (outlet: string | undefined, name: string) => {
  const word = (s: string) => s.trim().toLowerCase().split(/[\s,]+/)[0].replace(/[^a-z0-9]/g, "");
  const who = word(name); // empty for a name in Devanagari, so the manager types one
  return who ? [word(outlet ?? ""), who].filter(Boolean).join(".") : "";
};
/** No role to start with: a role filled in for them is easily missed, and the person then opens on someone else's job. */
const NEW_SIGN_IN = { staffId: "", username: "", displayName: "", role: "", password: "", phone: "" };

function SignIns({ outletId, manager, fail }: Props & { manager: boolean }) {
  const { outlet, has } = useOutletScope();
  const rooms = has("Hotel"), riders = has("Online");
  const { staff, load: loadStaff } = useStaff(outletId, fail);
  const [users, setUsers] = useState<User[] | null>(null);
  const [hotel, setHotel] = useState<{ on: boolean; only: boolean } | null>(null);
  const [code, setCode] = useState<{ user: string; code: string; expiresAt: string } | null>(null);
  const [add, setAdd] = useState(NEW_SIGN_IN);
  const [made, setMade] = useState<{ name: string; username: string; password: string; role: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [move, setMove] = useState<{ user: User; role: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const load = useCallback(() => { call<User[]>("/api/users").then(u => setUsers(u.filter(x => x.outletId === outletId))).catch(fail); }, [outletId, fail]);
  useEffect(load, [load]);
  useEffect(() => { if (rooms) call<{ on: boolean; only: boolean }>(`/api/outlets/${outletId}/hotel/settings`).then(setHotel).catch(() => {}); }, [outletId, rooms]);

  // A hotel without a restaurant has no tables, kitchen or riders, and a restaurant without rooms has no front desk.
  const jobs = (Object.keys(JOBS) as Job[]).filter(j => (riders || j !== "Rider") && (hotel?.only ? j === "FrontDesk" || j === "Cashier" : j !== "FrontDesk" || hotel?.on));
  const role = jobs.includes(add.role as Job) ? add.role : "";
  const free = (staff ?? []).filter(s => !s.userId);
  const pick = (staffId: string) => {
    const s = free.find(x => x.id === +staffId);
    setAdd(a => s ? { ...a, staffId, displayName: s.name, role: ROLE_FOR_JOB[s.role] ?? a.role, username: makeUsername(outlet?.name, s.name) } : { ...a, staffId });
  };

  async function create(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const u = await call<User>("/api/users", { method: "POST", body: JSON.stringify({ username: add.username, displayName: add.displayName, role, password: add.password, outletId, phone: add.phone || null }) });
      setMade({ name: u.displayName, username: u.username, password: add.password, role }); setCopied(false);
      const s = free.find(x => x.id === +add.staffId);
      setAdd(NEW_SIGN_IN); load();
      if (s) {
        await call(`/api/outlets/${outletId}/staff/${s.id}`, { method: "PUT", body: JSON.stringify({ name: s.name, role: s.role, hourlyRate: s.hourlyRate, monthlySalary: s.monthlySalary, inContributions: s.inContributions, userId: u.id }) });
        loadStaff();
      }
    } catch (err) { fail(err); } finally { setBusy(false); }
  }
  async function change(e: FormEvent) {
    e.preventDefault();
    if (!move) return;
    setBusy(true);
    try { await call(`/api/users/${move.user.id}/role`, { method: "PUT", body: JSON.stringify({ role: move.role }) }); setMove(null); load(); }
    catch (err) { fail(err); } finally { setBusy(false); }
  }
  const reset = (u: User) => call<{ code: string; expiresAt: string }>(`/api/users/${u.id}/reset-code`, { method: "POST" })
    .then(r => setCode({ user: u.displayName, ...r })).catch(fail);
  const active = (u: User) => call(`/api/users/${u.id}/active`, { method: "PUT", body: JSON.stringify({ active: !u.active }) }).then(load).catch(fail);
  if (!users) return <p className="sub">Loading…</p>;
  // The front desk has a site and a sign-in page of its own.
  const address = typeof window === "undefined" ? "" : `${window.location.origin}${made?.role === "FrontDesk" ? "/hotel-desk" : "/outlet"}`;
  const does = (r: string) => JOBS[r as Job]?.does;

  return (
    <>
      {code && <p className="notice">Reset code for {code.user}: <b className="code">{code.code}</b>. It works once, until {time(code.expiresAt)}. Give it to them in person.</p>}
      {made && (
        <Sheet title={`Give this to ${made.name}`} onClose={() => setMade(null)}>
          <div className="o-kv">
            <div style={{ gridColumn: "1 / -1" }}><span>Address</span><b style={{ overflowWrap: "anywhere" }}>{address}</b></div><div><span>Username</span><b>{made.username}</b></div>
            <div><span>First password</span><b className="code">{made.password}</b></div><div><span>Opens on</span><b>{JOBS[made.role as Job].pages[0].label}</b></div>
          </div>
          <button type="button" className="o-btn primary big" onClick={() => navigator.clipboard.writeText(`${address}\nUsername: ${made.username}\nFirst password: ${made.password}`).then(() => setCopied(true)).catch(fail)}><Icon name={copied ? "Check" : "ClipboardCheck"} size={18} />{copied ? "Copied" : "Copy"}</button>
          <p className="fo-foot">The password is shown only now. They choose their own the first time they sign in, on this website or in the phone app.</p>
        </Sheet>
      )}
      <section className="panel">
        <div className="panel-head"><h2 className="fo-cap">Sign-ins at this outlet</h2><span className="fo-note">Each person sees their own job. The front desk signs in at /hotel-desk</span></div>
        <div className="table-wrap"><table className="plain fo-table">
          <thead><tr><th>Name</th><th>Username</th><th>Role</th><th>Status</th><th /></tr></thead>
          <tbody>{users.map(u => (
            <tr key={u.id}>
              <td><b>{u.displayName}</b>{u.phone && <small>{u.phone}</small>}</td>
              <td>{u.username}</td><td>{roleLabel(u.role)}</td>
              <td>{!u.active ? <span className="badge bad">Off</span> : u.mustChangePassword ? <span className="badge warn">New password due</span> : <span className="badge ok">Active</span>}</td>
              <td className="num nowrap">
                {(!manager || u.role !== "Manager") && <><button type="button" className="small" onClick={() => setMove({ user: u, role: u.role })}>Change role</button>{" "}
                <button type="button" className="small" onClick={() => reset(u)} disabled={!u.active}>Reset code</button>{" "}
                <button type="button" className="small" onClick={() => active(u)}>{u.active ? "Turn off" : "Turn on"}</button></>}
              </td>
            </tr>
          ))}</tbody>
        </table></div>
      </section>
      {move && (
        <Sheet title={`Change ${move.user.displayName}'s role`} onClose={() => setMove(null)}>
          <form className="o-form" onSubmit={change}>
            <label>Role<select value={move.role} onChange={e => setMove({ ...move, role: e.target.value })}>{[...new Set([move.user.role as Job, ...jobs])].map(r => <option key={r} value={r}>{roleLabel(r)}</option>)}</select>
              <span className="hint">{does(move.role)}</span></label>
            <p className="sub">They keep their username and password, and are signed out now so the new dashboard opens next time.</p>
            <button type="submit" className="o-btn primary big" disabled={busy || move.role === move.user.role}>Change role</button>
          </form>
        </Sheet>
      )}
      <form className="panel op-form" onSubmit={create}>
        <h2 className="fo-cap">New sign-in</h2>
        <label>Who is it for<select value={add.staffId} onChange={e => pick(e.target.value)}><option value="">Someone not on the team list</option>{free.map(s => <option key={s.id} value={s.id}>{s.name} ({ROLE_LABEL[s.role] ?? s.role})</option>)}</select></label>
        <label>Name<input value={add.displayName} onChange={e => setAdd({ ...add, displayName: e.target.value })} required /></label>
        <label>Role<select value={role} onChange={e => setAdd({ ...add, role: e.target.value })} required><option value="" disabled>Choose their role</option>{jobs.map(r => <option key={r} value={r}>{roleLabel(r)}</option>)}</select></label>
        <label>Username<input value={add.username} onChange={e => setAdd({ ...add, username: e.target.value })} required minLength={3} autoComplete="off" autoCapitalize="none" /></label>
        <label>First password<input value={add.password} onChange={e => setAdd({ ...add, password: e.target.value })} required minLength={8} autoComplete="off" autoCapitalize="none" spellCheck={false} /></label>
        <label>Mobile (optional)<input type="tel" value={add.phone} onChange={e => setAdd({ ...add, phone: e.target.value })} /></label>
        {role && <p className="fo-foot"><b>{roleLabel(role)}:</b> {does(role)}</p>}
        <div className="op-actions wide"><button type="submit" className="pri small" disabled={busy}>Create sign-in</button><button type="button" className="small" onClick={() => setAdd({ ...add, password: makePassword() })}>Make a password</button></div>
        <p className="fo-foot">Another manager&apos;s sign-in is made by head office.</p>
      </form>
    </>
  );
}
