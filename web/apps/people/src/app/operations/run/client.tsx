"use client";
import Link from "@ng/ui/link";
import { useSearchParams } from "next/navigation";
import { useCallback, useEffect, useState, type ChangeEvent } from "react";
import { API_URL, call, SignedOut, upload } from "@ng/ui/api";

type Item = { index: number; text: string; photo: boolean; critical: boolean; ok: boolean | null; note: string | null; photoUrl: string | null; by: string | null };
type Run = { id: number; name: string; kind: string; date: string; startedBy: string; completedAt: string | null; completedBy: string | null; score: number | null;
  criticalFails: number; answered: number; total: number; items: Item[] };

/** Filling in an audit or onboarding list on the web (a tablet on a visit), or reading a finished one with its photos. */
export default function RunPage() {
  const q = useSearchParams();
  const outlet = q.get("outlet"), id = q.get("run");
  const [run, setRun] = useState<Run | null>(null);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setError(String((e as Error).message ?? e)); };
  const base = `/api/outlets/${outlet}/ops/runs/${id}`;
  const load = useCallback(() => { call<Run>(`/api/outlets/${outlet}/ops/runs/${id}`).then(setRun).catch(fail); }, [outlet, id]);
  useEffect(load, [load]);

  const answer = (i: Item, ok: boolean | null, note = i.note) =>
    call<Run>(`${base}/items/${i.index}`, { method: "PUT", body: JSON.stringify({ ok, note }) }).then(r => { setRun(r); setError(null); }).catch(fail);
  const photo = (i: Item) => async (e: ChangeEvent<HTMLInputElement>) => {
    const f = e.target.files?.[0];
    if (f) upload<Run>(`${base}/items/${i.index}/photo`, f, f.name).then(r => { setRun(r); setError(null); }).catch(fail);
  };
  const finish = () => call<Run>(`${base}/complete`, { method: "POST" }).then(r => { setRun(r); setError(null); }).catch(fail);

  if (!run) return error ? <p className="err">{error}</p> : <p className="muted">Loading…</p>;
  const done = !!run.completedAt;
  return (
    <>
      <p><Link href="/operations">← Operations</Link></p>
      <h1>{run.name}</h1>
      <p className="sub">
        Started {run.date} by {run.startedBy}.{" "}
        {done ? <>Finished by {run.completedBy}: <b>{Math.round((run.score ?? 0) * 100)}%</b>{run.criticalFails ? <span className="down"> · {run.criticalFails} critical failed</span> : null}</>
          : `${run.answered} of ${run.total} answered.`}
      </p>
      {error && <p className="err" role="alert">{error}</p>}
      <div className="ops-items">
        {run.items.map(i => (
          <div key={i.index} className={`card-lite ops-item ${i.ok === false ? "failed" : ""}`}>
            <div><b>{i.critical ? "⚠️ " : ""}{i.text}</b>{i.by && <div className="muted">{i.ok === null ? "" : i.ok ? "Passed" : "Failed"} · {i.by}</div>}
              {i.ok === false && !done && <input aria-label={`What's wrong: ${i.text}`} placeholder="What's wrong?" defaultValue={i.note ?? ""} style={{ width: "100%", marginTop: 6 }}
                onBlur={e => answer(i, false, e.target.value)} />}
              {done && i.note && <div className="muted">{i.note}</div>}
            </div>
            <div className="ops-controls">
              {!done && <>
                <button className={i.ok === true ? "primary" : ""} aria-pressed={i.ok === true} onClick={() => answer(i, true)}>✓ Pass</button>
                <button className={i.ok === false ? "primary" : ""} aria-pressed={i.ok === false} onClick={() => answer(i, false)}>✗ Fail</button>
              </>}
              {i.photoUrl && <a href={API_URL + i.photoUrl} target="_blank" rel="noreferrer">
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img src={API_URL + i.photoUrl} alt={`Photo for ${i.text}`} className="ops-thumb" /></a>}
              {i.photo && !done && <label className="primary" style={{ cursor: "pointer" }}>📷 {i.photoUrl ? "Retake" : "Photo"}
                <input type="file" accept="image/*" capture="environment" onChange={photo(i)} style={{ display: "none" }} /></label>}
            </div>
          </div>
        ))}
      </div>
      {!done && <p><button className="primary" disabled={run.answered < run.total} onClick={finish}>Finish and score</button></p>}
    </>
  );
}
