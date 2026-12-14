"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, PageHead, Pill, Sheet, time, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Point = { at: string; celsius: number; outOfRange: boolean };
type Sensor = { id: number; name: string; kind: string; minC: number; maxC: number; device: boolean; active: boolean; last: Point | null; status: string;
  checksToday: number; alarmsToday: number; series: Point[] };
type Alarm = { id: number; sensorId: number; sensor: string; at: string; celsius: number; minC: number; maxC: number; source: string; by: string | null; note: string | null };
type Temps = { sensors: Sensor[]; alarms: Alarm[]; inAlarm: number; due: number; checksToday: number; logEveryHours: number; kinds: string[] };

const KIND: Record<string, string> = { Fridge: "Fridge", WalkIn: "Walk-in chiller", Freezer: "Freezer", HotHold: "Hot holding" };
const STATUS: Record<string, { tone: "ok" | "warn" | "bad" | "mute"; text: string }> = {
  ok: { tone: "ok", text: "Safe" }, alarm: { tone: "bad", text: "Out of range" }, stale: { tone: "warn", text: "Sensor silent" },
  due: { tone: "warn", text: "Check due" }, none: { tone: "warn", text: "No reading yet" }, off: { tone: "mute", text: "Switched off" },
};
const c1 = (n: number) => `${n.toFixed(1)} °C`;

/** HACCP cold chain: every fridge, freezer and hot-hold unit, read by a Wi-Fi sensor or by hand, with alarms to managers when out of range. */
export default function FoodSafetyPage() {
  const { outletId: id, manager } = useOutletScope();
  const t = useLoad<Temps>(id ? `/api/outlets/${id}/temps` : null, 30000);
  const toast = useToast();
  const [log, setLog] = useState<Sensor | null>(null);
  const [edit, setEdit] = useState<Sensor | "new" | null>(null);
  const [key, setKey] = useState<{ name: string; key: string } | null>(null);
  const v = t.data;
  if (!id || !v) return t.error ? <Empty icon="TriangleAlert" title="Food safety didn't load">{t.error}</Empty> : <Loading />;

  const newKey = async (s: Sensor) => {
    if (!window.confirm(`Make a new key for ${s.name}? The sensor stops reporting until you put the new key in it.`)) return;
    try { const r = await call<{ deviceKey: string }>(`/api/outlets/${id}/temps/sensors/${s.id}/key`, { method: "POST" }); setKey({ name: s.name, key: r.deviceKey }); }
    catch (e) { toast.fail(e); }
  };

  return (
    <>
      <PageHead title="Food safety" sub={`Cold food at 5 °C or below, frozen at -15 °C or below, hot food held at 63 °C or above. Units without a sensor need a hand check every ${v.logEveryHours} hours.`}>
        {manager && <button type="button" className="o-btn primary" onClick={() => setEdit("new")}><Icon name="Plus" size={18} />Add a unit</button>}
      </PageHead>
      <div className="o-kpis">
        <div className={v.inAlarm ? "bad" : "good"}><span>Out of range now</span><b>{v.inAlarm}</b><small>managers get a push</small></div>
        <div className={v.due ? "bad" : ""}><span>Needs a check</span><b>{v.due}</b><small>due, silent or never read</small></div>
        <div><span>Hand checks today</span><b>{v.checksToday}</b><small>logged on this page or the staff app</small></div>
        <div><span>Alarms, last 7 days</span><b>{v.alarms.length}</b><small>with what was done</small></div>
      </div>
      {v.sensors.length === 0 ? <Empty icon="Thermometer" title="No units yet">Add each fridge, freezer and bain-marie. A sensor is optional: staff can log by hand.</Empty> :
        <div className="fs-grid">{v.sensors.map(s => {
          const st = STATUS[s.status] ?? STATUS.none;
          return (
            <section key={s.id} className={`o-card fs-unit fs-${s.status}`}>
              <div className="fs-top"><div><b>{s.name}</b><small>{KIND[s.kind] ?? s.kind} · safe {c1(s.minC)} to {c1(s.maxC)} · {s.device ? "sensor" : "hand log"}</small></div>
                <Pill tone={st.tone}>{st.text}</Pill></div>
              <div className="fs-now"><b>{s.last ? c1(s.last.celsius) : "–"}</b><small>{s.last ? `at ${time(s.last.at)}` : "no reading"}</small></div>
              <Spark s={s} />
              <div className="fs-foot"><small>{s.checksToday} hand check{s.checksToday === 1 ? "" : "s"} today{s.alarmsToday ? ` · ${s.alarmsToday} out of range` : ""}</small>
                <span>{manager && <button type="button" className="o-btn small" onClick={() => setEdit(s)}>Edit</button>}
                  {manager && s.device && <button type="button" className="o-btn small" onClick={() => newKey(s)}>New key</button>}
                  {s.active && <button type="button" className="o-btn primary small" onClick={() => setLog(s)}>Log temp</button>}</span></div>
            </section>);
        })}</div>}
      <section className="o-card"><div className="o-card-head"><h2>Out-of-range log</h2><p>Last 7 days, with the corrective action. Keep this for inspections.</p></div>
        {v.alarms.length === 0 ? <p className="sub">Nothing out of range. Well done.</p> :
          <div className="o-scroll"><table className="o-table"><thead><tr><th>When</th><th>Unit</th><th className="num">Reading</th><th>Safe range</th><th>By</th><th>What was done</th></tr></thead>
            <tbody>{v.alarms.map(a => <tr key={a.id}><td>{when(a.at)}</td><td><b>{a.sensor}</b></td><td className="num" style={{ color: "var(--bad)", fontWeight: 700 }}>{c1(a.celsius)}</td>
              <td>{c1(a.minC)} to {c1(a.maxC)}</td><td>{a.source === "device" ? "Sensor" : a.by ?? "Staff"}</td><td>{a.note ?? <small>No note (sensor reading)</small>}</td></tr>)}</tbody></table></div>}
      </section>
      <details className="o-card"><summary><b>Connecting a sensor</b></summary>
        <p className="sub">Any Wi-Fi board can report, for example an ESP32 with a waterproof DS18B20 probe (about ₹400 / रु 700). Every 1 to 5 minutes it sends
          <code> POST /api/iot/temps</code> with the header <code>X-Device-Key</code> set to the unit&apos;s key and a body like <code>{`{"celsius": 3.4}`}</code>.
          One reading out of range is ignored as a door opening; two in a row alarm the managers. If a sensor goes quiet for 30 minutes, the unit shows &quot;Sensor silent&quot;.</p></details>
      {log && <LogSheet s={log} outletId={id} onClose={() => setLog(null)} onDone={out => { setLog(null); t.reload(); toast.show(out ? "Logged. Managers have been alerted." : "Logged", out); }} />}
      {edit && <UnitSheet s={edit === "new" ? null : edit} kinds={v.kinds} outletId={id} onClose={() => setEdit(null)}
        onDone={(name, k) => { setEdit(null); t.reload(); if (k) setKey({ name, key: k }); else toast.show("Saved"); }} />}
      {key && <Sheet title={`Sensor key for ${key.name}`} onClose={() => setKey(null)}>
        <p className="sub">Put this key in the sensor now. It is shown only once; make a new one if it is lost.</p>
        <p className="fs-key"><code>{key.key}</code></p>
        <button type="button" className="o-btn primary big" onClick={() => { navigator.clipboard?.writeText(key.key); toast.show("Copied"); }}>Copy key</button>
      </Sheet>}
      {toast.node}
    </>
  );
}

/** The last 24 hours as a small line, with the safe range shaded. */
function Spark({ s }: { s: Sensor }) {
  if (s.series.length < 2) return <div className="fs-spark empty"><small>{s.series.length ? "One reading in the last 24 hours" : "No readings in the last 24 hours"}</small></div>;
  const lo = Math.min(s.minC - 2, ...s.series.map(p => p.celsius)), hi = Math.max(s.maxC + 2, ...s.series.map(p => p.celsius));
  const t0 = Date.parse(s.series[0].at), t1 = Math.max(t0 + 1, Date.parse(s.series[s.series.length - 1].at));
  const x = (p: Point) => ((Date.parse(p.at) - t0) / (t1 - t0)) * 300, y = (c: number) => 60 - ((c - lo) / (hi - lo)) * 60;
  return (
    <svg className="fs-spark" viewBox="0 0 300 60" preserveAspectRatio="none" role="img" aria-label={`Last 24 hours of ${s.name}`}>
      <rect x="0" width="300" y={y(s.maxC)} height={y(s.minC) - y(s.maxC)} className="fs-safe" />
      <polyline points={s.series.map(p => `${x(p)},${y(p.celsius)}`).join(" ")} className="fs-line" vectorEffect="non-scaling-stroke" />
      {s.series.filter(p => p.outOfRange).map(p => <circle key={p.at} cx={x(p)} cy={y(p.celsius)} r="2.5" className="fs-bad" />)}
    </svg>
  );
}

function LogSheet({ s, outletId, onClose, onDone }: { s: Sensor; outletId: number; onClose: () => void; onDone: (out: boolean) => void }) {
  const [c, setC] = useState("");
  const [note, setNote] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const n = Number(c);
  const out = c !== "" && !Number.isNaN(n) && (n < s.minC || n > s.maxC);
  const save = () => call<{ outOfRange: boolean }>(`/api/outlets/${outletId}/temps/readings`, { method: "POST", body: JSON.stringify({ sensorId: s.id, celsius: n, note }) })
    .then(r => onDone(r.outOfRange)).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={`Log temperature: ${s.name}`} onClose={onClose}>
      <div className="o-form">
        <label>Probe reading in °C (safe {c1(s.minC)} to {c1(s.maxC)})<input inputMode="decimal" autoFocus value={c} onChange={e => setC(e.target.value)} placeholder="3.5" /></label>
        {out && <p className="o-error">Out of range. Say what you did: moved food to another unit, threw it away, called for repair.</p>}
        <label>{out ? "What you did" : "Note (optional)"}<input value={note} maxLength={300} onChange={e => setNote(e.target.value)} /></label>
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" disabled={c === "" || Number.isNaN(n)} onClick={save}><Icon name="Check" size={18} />Save reading</button>
      </div>
    </Sheet>
  );
}

function UnitSheet({ s, kinds, outletId, onClose, onDone }: { s: Sensor | null; kinds: string[]; outletId: number; onClose: () => void; onDone: (name: string, key: string | null) => void }) {
  const [f, setF] = useState({ name: s?.name ?? "", kind: s?.kind ?? "Fridge", minC: s ? String(s.minC) : "", maxC: s ? String(s.maxC) : "", device: s?.device ?? false, active: s?.active ?? true });
  const [err, setErr] = useState<string | null>(null);
  const save = () => call<{ deviceKey: string | null }>(`/api/outlets/${outletId}/temps/sensors${s ? `/${s.id}` : ""}`, { method: s ? "PUT" : "POST",
    body: JSON.stringify({ ...f, minC: f.minC === "" ? null : Number(f.minC), maxC: f.maxC === "" ? null : Number(f.maxC) }) })
    .then(r => onDone(f.name, r.deviceKey)).catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={s ? `Edit ${s.name}` : "Add a unit"} onClose={onClose}>
      <div className="o-form">
        <label>Name<input value={f.name} maxLength={60} onChange={e => setF({ ...f, name: e.target.value })} placeholder="Walk-in chiller" /></label>
        <label>Kind<select value={f.kind} onChange={e => setF({ ...f, kind: e.target.value, minC: "", maxC: "" })}>{kinds.map(k => <option key={k} value={k}>{KIND[k] ?? k}</option>)}</select></label>
        <div className="o-grid" style={{ gridTemplateColumns: "1fr 1fr", gap: 12 }}>
          <label>Lowest safe °C<input inputMode="decimal" value={f.minC} onChange={e => setF({ ...f, minC: e.target.value })} placeholder="default" /></label>
          <label>Highest safe °C<input inputMode="decimal" value={f.maxC} onChange={e => setF({ ...f, maxC: e.target.value })} placeholder="default" /></label>
        </div>
        <label className="o-check"><input type="checkbox" checked={f.device} onChange={e => setF({ ...f, device: e.target.checked })} />It has a Wi-Fi sensor (you get a key to put in it)</label>
        {s && <label className="o-check"><input type="checkbox" checked={f.active} onChange={e => setF({ ...f, active: e.target.checked })} />In use</label>}
        {err && <p className="o-error">{err}</p>}
        <button type="button" className="o-btn primary big" onClick={save}><Icon name="Check" size={18} />Save</button>
      </div>
    </Sheet>
  );
}
