"use client";
import Link from "@ng/ui/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Summary = { id: number; name: string; kind: string; date: string; completedAt: string | null; score: number | null; criticalFails: number; answered: number; total: number };
type Row = { outletId: number; outlet: string; dailyDone: number; dailyTotal: number; dailyMissing: string[]; lastAudit: Summary | null; openActions: number; overdue: number; onboarding: Summary | null };
type Item = { text: string; photo: boolean; critical: boolean };
type Template = { id: number; name: string; kind: "Daily" | "Audit" | "Onboarding"; countryCode: string | null; active: boolean; sortOrder: number; items: Item[] };

const pct = (v: number | null) => (v === null ? "—" : `${Math.round(v * 100)}%`);

/** Head office's view of operations: today's checklists everywhere, audit scores, open actions, onboarding, and the lists themselves. */
export default function OperationsPage() {
  const router = useRouter();
  const [rows, setRows] = useState<Row[] | null>(null);
  const [templates, setTemplates] = useState<Template[]>([]);
  const [edit, setEdit] = useState<Template | null>(null);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setError(String((e as Error).message ?? e)); };

  const load = useCallback(() => {
    call<Row[]>("/api/ops/overview").then(setRows).catch(fail);
    call<Template[]>("/api/ops/templates").then(setTemplates).catch(fail);
  }, []);
  useEffect(load, [load]);

  const start = (outletId: number, templateId: number) =>
    call<{ id: number }>(`/api/outlets/${outletId}/ops/runs`, { method: "POST", body: JSON.stringify({ templateId }) })
      .then(r => router.push(`/operations/run?outlet=${outletId}&run=${r.id}`)).catch(fail);
  const save = () => edit && call<Template>(edit.id ? `/api/ops/templates/${edit.id}` : "/api/ops/templates", { method: edit.id ? "PUT" : "POST", body: JSON.stringify(edit) })
    .then(() => { setEdit(null); load(); }).catch(fail);
  const audits = templates.filter(t => t.kind === "Audit" && t.active);
  const onboarding = templates.find(t => t.kind === "Onboarding" && t.active);

  return (
    <>
      <PageHead title="Operations" sub="Checklists, audits and things to put right."
        help={<>Opening and closing checklists at every outlet today, hygiene and brand audit scores, things to put right, and new outlets being set up.</>} />
      {error && <p className="err" role="alert">{error}</p>}
      {rows && <div className="scroll"><table>
        <thead><tr><th>Outlet</th><th>Today&apos;s checklists</th><th>Last audit</th><th className="num">To put right</th><th>Onboarding</th><th /></tr></thead>
        <tbody>{rows.map(r => (
          <tr key={r.outletId}>
            <td><b>{r.outlet}</b></td>
            <td>{r.dailyDone === r.dailyTotal ? <span className="up">All {r.dailyTotal} done</span>
              : <span className={r.dailyDone === 0 ? "down" : ""}>{r.dailyDone} of {r.dailyTotal} · missing {r.dailyMissing.join(", ")}</span>}</td>
            <td>{r.lastAudit ? <Link href={`/operations/run?outlet=${r.outletId}&run=${r.lastAudit.id}`}>
              {pct(r.lastAudit.score)} on {r.lastAudit.date}{r.lastAudit.criticalFails ? <span className="down"> · {r.lastAudit.criticalFails} critical</span> : null}</Link> : "Never audited"}</td>
            <td className="num">{r.openActions}{r.overdue ? <span className="down"> ({r.overdue} overdue)</span> : null}</td>
            <td>{r.onboarding ? <Link href={`/operations/run?outlet=${r.outletId}&run=${r.onboarding.id}`}>{r.onboarding.answered} of {r.onboarding.total} steps</Link> : "—"}</td>
            <td style={{ whiteSpace: "nowrap" }}>
              {audits.map(a => <button key={a.id} onClick={() => start(r.outletId, a.id)}>Start {a.name.toLowerCase()}</button>)}{" "}
              {onboarding && !r.onboarding && <button onClick={() => start(r.outletId, onboarding.id)}>Start onboarding</button>}
            </td>
          </tr>
        ))}</tbody>
      </table></div>}

      <h2>The lists</h2>
      <p className="muted">These are starting lists. Change them to your own standards and local rules. ⚠️ critical items that fail must be put right by the next day, with a photo; 📷 items need a photo to pass.</p>
      <div className="scroll"><table>
        <thead><tr><th>List</th><th>Kind</th><th>Where</th><th className="num">Items</th><th /></tr></thead>
        <tbody>{templates.map(t => (
          <tr key={t.id} style={{ opacity: t.active ? 1 : 0.5 }}>
            <td>{t.name}</td><td>{t.kind}</td><td>{t.countryCode ?? "Every outlet"}</td><td className="num">{t.items.length}</td>
            <td><button onClick={() => setEdit(structuredClone(t))}>Edit</button></td>
          </tr>
        ))}</tbody>
      </table></div>
      <p><button onClick={() => setEdit({ id: 0, name: "", kind: "Daily", countryCode: null, active: true, sortOrder: templates.length + 1, items: [{ text: "", photo: false, critical: false }] })}>New list</button></p>

      {edit && (
        <section className="card-lite">
          <div className="filters">
            <label>Name <input style={{ width: 260 }} value={edit.name} onChange={e => setEdit({ ...edit, name: e.target.value })} /></label>
            <label>Kind <select value={edit.kind} onChange={e => setEdit({ ...edit, kind: e.target.value as Template["kind"] })}>
              <option value="Daily">Daily (outlet staff)</option><option value="Audit">Audit (head office)</option><option value="Onboarding">Onboarding (new outlet)</option></select></label>
            <label>Where <select value={edit.countryCode ?? ""} onChange={e => setEdit({ ...edit, countryCode: e.target.value || null })}>
              <option value="">Every outlet</option><option value="NP">Nepal</option><option value="IN">India</option></select></label>
            <label><input type="checkbox" style={{ width: "auto", minHeight: 0 }} checked={edit.active} onChange={e => setEdit({ ...edit, active: e.target.checked })} /> In use</label>
          </div>
          <table><tbody>{edit.items.map((it, i) => (
            <tr key={i}>
              <td style={{ width: "70%" }}><input aria-label={`Item ${i + 1}`} style={{ width: "100%" }} value={it.text}
                onChange={e => setEdit({ ...edit, items: edit.items.map((x, j) => (j === i ? { ...x, text: e.target.value } : x)) })} /></td>
              <td><label><input type="checkbox" style={{ width: "auto", minHeight: 0 }} checked={it.photo} onChange={e => setEdit({ ...edit, items: edit.items.map((x, j) => (j === i ? { ...x, photo: e.target.checked } : x)) })} /> 📷</label></td>
              <td><label><input type="checkbox" style={{ width: "auto", minHeight: 0 }} checked={it.critical} onChange={e => setEdit({ ...edit, items: edit.items.map((x, j) => (j === i ? { ...x, critical: e.target.checked } : x)) })} /> ⚠️</label></td>
              <td><button aria-label={`Remove item ${i + 1}`} onClick={() => setEdit({ ...edit, items: edit.items.filter((_, j) => j !== i) })}>✕</button></td>
            </tr>
          ))}</tbody></table>
          <p>
            <button onClick={() => setEdit({ ...edit, items: [...edit.items, { text: "", photo: false, critical: false }] })}>Add item</button>{" "}
            <button className="primary" onClick={save}>Save list</button>{" "}
            <button onClick={() => setEdit(null)}>Cancel</button>
          </p>
          <p className="muted">Checklists already filled in keep the items they had.</p>
        </section>
      )}
    </>
  );
}
