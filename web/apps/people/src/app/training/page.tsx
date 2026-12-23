"use client";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Lesson = { title: string; text: string; videoUrl: string | null };
type Question = { text: string; options: string[]; answer: number };
type Course = { id: number; title: string; summary: string | null; roles: string[]; countryCode: string | null; required: boolean; refreshMonths: number | null;
  passPercent: number; lessons: Lesson[]; quiz: Question[]; active: boolean; sortOrder: number; passed: number; tries: number };
type Cell = { courseId: number; status: string; validUntil: string | null; lastScore: number | null };
type Outlet = { outletId: number; outlet: string; people: number; requiredDone: number; requiredTotal: number; expired: number;
  courses: { id: number; title: string; required: boolean }[];
  peopleRows: { userId: number; name: string; role: string; requiredDone: number; requiredTotal: number; courses: Cell[] }[] };
type Draft = Omit<Course, "id" | "passed" | "tries"> & { id: number | null };

const ROLES = ["Manager", "Cashier", "Cook", "TableManager", "Rider", "FrontDesk"];
const ROLE_LABEL: Record<string, string> = { TableManager: "Table manager", FrontDesk: "Front desk" };
const CELL: Record<string, [string, string]> = {
  Done: ["✓", "Passed"], DueSoon: ["⏰", "Due again soon"], Expired: ["⚠", "Expired"], Failed: ["✗", "Not passed yet"], NotStarted: ["·", "Not started"],
};
const pct = (a: number, b: number) => (b === 0 ? "–" : `${Math.round((100 * a) / b)}%`);
const empty: Draft = { id: null, title: "", summary: "", roles: [], countryCode: null, required: true, refreshMonths: null, passPercent: 80,
  lessons: [{ title: "", text: "", videoUrl: null }], quiz: [{ text: "", options: ["", ""], answer: 0 }], active: true, sortOrder: 10 };

/** Staff training: who in each outlet is up to date, and the courses themselves. */
export default function TrainingPage() {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [courses, setCourses] = useState<Course[]>([]);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const load = useCallback(() => {
    call<Outlet[]>("/api/training/compliance").then(o => { setOutlets(o); setOutletId(cur => cur ?? o[0]?.outletId ?? null); }).catch(fail);
    call<Course[]>("/api/training/courses").then(setCourses).catch(fail);
  }, []);
  useEffect(() => { load(); }, [load]);

  const o = outlets.find(x => x.outletId === outletId);
  const done = outlets.reduce((a, x) => a + x.requiredDone, 0), total = outlets.reduce((a, x) => a + x.requiredTotal, 0);

  async function save() {
    if (!draft) return;
    setMsg(null);
    const body = { ...draft, summary: draft.summary || null, lessons: draft.lessons.map(l => ({ ...l, videoUrl: l.videoUrl || null })) };
    try {
      if (draft.id === null) await call("/api/training/courses", { method: "POST", body: JSON.stringify(body) });
      else await call(`/api/training/courses/${draft.id}`, { method: "PUT", body: JSON.stringify(body) });
      setDraft(null); setMsg("Course saved."); load();
    } catch (e) { fail(e); }
  }
  const upd = (p: Partial<Draft>) => draft && setDraft({ ...draft, ...p });
  const setLesson = (i: number, p: Partial<Lesson>) => draft && upd({ lessons: draft.lessons.map((l, k) => (k === i ? { ...l, ...p } : l)) });
  const setQ = (i: number, p: Partial<Question>) => draft && upd({ quiz: draft.quiz.map((q, k) => (k === i ? { ...q, ...p } : q)) });

  return (
    <>
      <PageHead title="Staff training" sub="Courses, and who has passed them."
        help={<>Short courses staff take on their phone (Rota tab): read the lessons, pass the quiz. Required courses count towards each outlet&apos;s score; refresher courses like food safety expire and must be taken again. The starting courses are examples: replace them with your own standards and local food-safety rules.</>} />
      <div className="kpis">
        <div><b>{pct(done, total)}</b><span>Required training up to date</span></div>
        <div><b>{outlets.reduce((a, x) => a + x.people, 0)}</b><span>Staff with logins</span></div>
        <div><b className={outlets.some(x => x.expired) ? "err" : ""}>{outlets.reduce((a, x) => a + x.expired, 0)}</b><span>Expired passes</span></div>
        <div><b>{courses.filter(c => c.active).length}</b><span>Active courses</span></div>
      </div>

      <h2>Outlets</h2>
      <div className="chips" style={{ marginBottom: 14 }}>
        {outlets.map(x => <button key={x.outletId} className={`chip ${x.outletId === outletId ? "on" : ""}`} onClick={() => setOutletId(x.outletId)}>
          {x.outlet} · {pct(x.requiredDone, x.requiredTotal)}{x.expired ? ` · ${x.expired} expired` : ""}</button>)}
      </div>
      {o && <div className="scroll"><table className="matrix">
        <thead><tr><th>Person</th><th>Role</th><th className="num">Required</th>{o.courses.map(c => <th key={c.id}>{c.title}{c.required ? "" : " (optional)"}</th>)}</tr></thead>
        <tbody>
          {o.peopleRows.length === 0 && <tr><td colSpan={3 + o.courses.length} className="sub">No staff logins at this outlet yet.</td></tr>}
          {o.peopleRows.map(p => (
            <tr key={p.userId}>
              <td><b>{p.name}</b></td><td>{ROLE_LABEL[p.role] ?? p.role}</td>
              <td className="num">{p.requiredDone}/{p.requiredTotal}</td>
              {o.courses.map(c => {
                const cell = p.courses.find(x => x.courseId === c.id);
                if (!cell) return <td key={c.id} className="sub">n/a</td>;
                const [icon, label] = CELL[cell.status];
                return <td key={c.id} className={`cell ${cell.status}`} title={label}>{icon} {label}{cell.validUntil && cell.status !== "NotStarted" ? <div className="sub" style={{ margin: 0, fontSize: 12 }}>until {cell.validUntil}</div> : null}{cell.status === "Failed" && cell.lastScore !== null ? <div className="sub" style={{ margin: 0, fontSize: 12 }}>last {cell.lastScore}%</div> : null}</td>;
              })}
            </tr>
          ))}
        </tbody>
      </table></div>}

      <h2>Courses</h2>
      {msg && <p role="status">{msg}</p>}
      <div className="scroll"><table>
        <thead><tr><th>Course</th><th>Who</th><th>Country</th><th className="num">Lessons</th><th className="num">Questions</th><th>Pass</th><th>Refresh</th><th className="num">People passed</th><th /></tr></thead>
        <tbody>{courses.map(c => (
          <tr key={c.id} style={{ opacity: c.active ? 1 : 0.5 }}>
            <td><b>{c.title}</b>{c.required ? <span className="pill" style={{ marginLeft: 6 }}>Required</span> : null}<div className="sub" style={{ margin: 0, fontSize: 13 }}>{c.summary}</div></td>
            <td>{c.roles.length ? c.roles.map(r => ROLE_LABEL[r] ?? r).join(", ") : "Everyone"}</td><td>{c.countryCode === "NP" ? "Nepal" : c.countryCode === "IN" ? "India" : "Both"}</td>
            <td className="num">{c.lessons.length}</td><td className="num">{c.quiz.length}</td><td>{c.passPercent}%</td>
            <td>{c.refreshMonths ? `Every ${c.refreshMonths} months` : "Never"}</td><td className="num">{c.passed}</td>
            <td><button className="linkish" onClick={() => setDraft({ ...c, summary: c.summary ?? "" })}>Edit</button></td>
          </tr>))}</tbody>
      </table></div>
      {!draft && <p><button onClick={() => setDraft(empty)}>New course</button></p>}

      {draft && <div className="card" style={{ display: "grid", gap: 12, maxWidth: 820 }}>
        <h3 style={{ margin: 0 }}>{draft.id === null ? "New course" : `Edit: ${draft.title}`}</h3>
        <div className="filters">
          <label style={{ flex: "1 1 260px" }}>Title<input value={draft.title} onChange={e => upd({ title: e.target.value })} /></label>
          <label>Country<select value={draft.countryCode ?? ""} onChange={e => upd({ countryCode: e.target.value || null })}>
            <option value="">Both</option><option value="NP">Nepal</option><option value="IN">India</option></select></label>
          <label>Pass mark %<input inputMode="numeric" value={draft.passPercent} onChange={e => upd({ passPercent: Number(e.target.value) || 0 })} style={{ width: 80 }} /></label>
          <label>Refresh every (months)<input inputMode="numeric" value={draft.refreshMonths ?? ""} placeholder="never" onChange={e => upd({ refreshMonths: e.target.value ? Number(e.target.value) : null })} style={{ width: 100 }} /></label>
          <label>Order<input inputMode="numeric" value={draft.sortOrder} onChange={e => upd({ sortOrder: Number(e.target.value) || 0 })} style={{ width: 70 }} /></label>
        </div>
        <label className="sub" style={{ margin: 0 }}>Summary<input value={draft.summary ?? ""} onChange={e => upd({ summary: e.target.value })} /></label>
        <div className="chips">
          <span className="sub" style={{ margin: 0, alignSelf: "center" }}>Who takes it:</span>
          {ROLES.map(r => <button key={r} type="button" className={`chip ${draft.roles.includes(r) ? "on" : ""}`}
            onClick={() => upd({ roles: draft.roles.includes(r) ? draft.roles.filter(x => x !== r) : [...draft.roles, r] })}>{ROLE_LABEL[r] ?? r}</button>)}
          <span className="sub" style={{ margin: 0, alignSelf: "center" }}>{draft.roles.length ? "" : "(none picked = everyone)"}</span>
        </div>
        <div className="chips">
          <button type="button" className={`chip ${draft.required ? "on" : ""}`} onClick={() => upd({ required: !draft.required })}>Required</button>
          <button type="button" className={`chip ${draft.active ? "on" : ""}`} onClick={() => upd({ active: !draft.active })}>Active</button>
        </div>

        <h3 style={{ margin: "8px 0 0" }}>Lessons</h3>
        {draft.lessons.map((l, i) => <div key={i} className="card-lite" style={{ display: "grid", gap: 6 }}>
          <div className="filters">
            <label style={{ flex: 1 }}>Lesson {i + 1} title<input value={l.title} onChange={e => setLesson(i, { title: e.target.value })} /></label>
            <label style={{ flex: 1 }}>Video link (optional, https://)<input value={l.videoUrl ?? ""} onChange={e => setLesson(i, { videoUrl: e.target.value })} /></label>
            {draft.lessons.length > 1 && <button type="button" className="linkish" onClick={() => upd({ lessons: draft.lessons.filter((_, k) => k !== i) })}>Remove</button>}
          </div>
          <textarea rows={4} value={l.text} onChange={e => setLesson(i, { text: e.target.value })} aria-label={`Lesson ${i + 1} text`} />
        </div>)}
        <div><button type="button" className="linkish" onClick={() => upd({ lessons: [...draft.lessons, { title: "", text: "", videoUrl: null }] })}>+ Add a lesson</button></div>

        <h3 style={{ margin: "8px 0 0" }}>Quiz</h3>
        {draft.quiz.map((q, i) => <div key={i} className="card-lite" style={{ display: "grid", gap: 6 }}>
          <div className="filters">
            <label style={{ flex: 1 }}>Question {i + 1}<input value={q.text} onChange={e => setQ(i, { text: e.target.value })} /></label>
            {draft.quiz.length > 1 && <button type="button" className="linkish" onClick={() => upd({ quiz: draft.quiz.filter((_, k) => k !== i) })}>Remove</button>}
          </div>
          {q.options.map((op, k) => <div key={k} style={{ display: "flex", gap: 8, alignItems: "center" }}>
            <input type="radio" name={`q${i}`} checked={q.answer === k} onChange={() => setQ(i, { answer: k })} aria-label={`Answer ${k + 1} is right`} style={{ width: "auto" }} />
            <input value={op} onChange={e => setQ(i, { options: q.options.map((x, j) => (j === k ? e.target.value : x)) })} aria-label={`Answer ${k + 1}`} />
            {q.options.length > 2 && <button type="button" className="linkish" onClick={() => setQ(i, { options: q.options.filter((_, j) => j !== k), answer: q.answer >= k && q.answer > 0 ? q.answer - 1 : q.answer })}>✕</button>}
          </div>)}
          {q.options.length < 6 && <div><button type="button" className="linkish" onClick={() => setQ(i, { options: [...q.options, ""] })}>+ Add an answer</button> <span className="sub">Tick the right answer.</span></div>}
        </div>)}
        <div><button type="button" className="linkish" onClick={() => upd({ quiz: [...draft.quiz, { text: "", options: ["", ""], answer: 0 }] })}>+ Add a question</button></div>
        <div style={{ display: "flex", gap: 10 }}><button onClick={save}>Save course</button><button className="linkish" onClick={() => setDraft(null)}>Cancel</button></div>
      </div>}
    </>
  );
}
