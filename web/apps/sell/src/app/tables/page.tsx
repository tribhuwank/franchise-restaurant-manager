"use client";
import { useEffect, useState } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { since, useOutlets } from "@ng/ui/outlets";

type Table = { id: number; name: string; seats: number; area: string | null; active: boolean; call: string | null; callAt: string | null;
  tab: { id: number; covers: number; openedAt: string; rounds: number; total: number; billing: boolean } | null };

function state(t: Table): { label: string; tone: string } {
  if (!t.active) return { label: "Not in use", tone: "done" };
  if (t.call) return { label: t.call === "Bill" ? "Asking for the bill" : "Calling staff", tone: "bad" };
  if (t.tab?.billing) return { label: "Bill printed", tone: "warn" };
  if (t.tab) return { label: "Occupied", tone: "info" };
  return { label: "Free", tone: "ok" };
}

export default function Tables() {
  const { outlets, error: outletError } = useOutlets();
  const [outlet, setOutlet] = useState<number | null>(null);
  const [area, setArea] = useState<string>("all");
  const [tables, setTables] = useState<Table[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [tick, setTick] = useState(0);
  const current = outlet ?? outlets?.[0]?.id ?? null;
  const currency = outlets?.find(o => o.id === current)?.currency;

  useEffect(() => { const t = setInterval(() => setTick(n => n + 1), 20_000); return () => clearInterval(t); }, []);
  useEffect(() => {
    if (current == null) return;
    let live = true;
    call<Table[]>(`/api/outlets/${current}/tables`).then(t => { if (live) { setTables(t); setError(null); } })
      .catch(e => { if (live && !(e instanceof SignedOut)) setError(String(e?.message ?? e)); });
    return () => { live = false; };
  }, [current, tick]);

  if (outletError || error) return <p className="err">Can&apos;t load tables: {outletError ?? error}</p>;
  const all = tables ?? [];
  const areas = [...new Set(all.map(t => t.area ?? "Main"))];
  const shown = all.filter(t => area === "all" || (t.area ?? "Main") === area);
  const active = all.filter(t => t.active);
  const busy = active.filter(t => t.tab).length;
  const seatsUsed = active.reduce((a, t) => a + (t.tab?.covers ?? 0), 0);
  const seats = active.reduce((a, t) => a + t.seats, 0);

  return (
    <div className="dash">
      <div className="dash-head">
        <div><h1>Tables</h1><p className="sub">Live from the outlet&apos;s floor, refreshed every 20 seconds. Staff open and close tables on the phone app.</p></div>
      </div>
      <div className="chips">
        {(outlets ?? []).map(o => <button key={o.id} type="button" className={`chip${current === o.id ? " on" : ""}`} onClick={() => { setOutlet(o.id); setArea("all"); setTables(null); }}>{o.name}</button>)}
      </div>
      <section className="stat-row four">
        <div className="stat"><i className="dot orange"><Icon name="Armchair" /></i><b>{tables ? busy : "…"}<small>/{active.length}</small></b><span>Tables occupied</span></div>
        <div className="stat"><i className="dot mint"><Icon name="Utensils" /></i><b>{tables ? active.length - busy : "…"}</b><span>Free tables</span></div>
        <div className="stat"><i className="dot yellow"><Icon name="Users" /></i><b>{tables ? seatsUsed : "…"}<small>/{seats}</small></b><span>Guests seated</span></div>
        <div className="stat"><i className="dot salmon"><Icon name="Bell" /></i><b>{tables ? active.filter(t => t.call).length : "…"}</b><span>Calling for staff</span></div>
      </section>
      <section className="panel">
        <div className="pills" role="tablist">
          <button type="button" role="tab" aria-selected={area === "all"} className={area === "all" ? "on" : undefined} onClick={() => setArea("all")}>All areas<span>{all.length}</span></button>
          {areas.map(a => <button key={a} type="button" role="tab" aria-selected={area === a} className={area === a ? "on" : undefined} onClick={() => setArea(a)}>{a}<span>{all.filter(t => (t.area ?? "Main") === a).length}</span></button>)}
        </div>
        {!tables ? <p className="sub">Loading…</p> : shown.length === 0 ? <p className="empty">No tables set up yet. Managers add them on the phone app.</p> : (
          <div className="table-cards">
            {shown.map(t => {
              const s = state(t);
              return (
                <div key={t.id} className={`table-card ${s.tone}${t.active ? "" : " off"}`}>
                  <div className="tc-top"><b>{t.name}</b><span className={`badge ${s.tone}`}>{s.label}</span></div>
                  <p className="sub"><Icon name="Users" size={14} /> {t.seats} seats · {t.area ?? "Main"}</p>
                  {t.tab ? (
                    <div className="tc-tab">
                      <span>{t.tab.covers} guests · {t.tab.rounds} {t.tab.rounds === 1 ? "round" : "rounds"}</span>
                      <b>{money(t.tab.total, currency)}</b>
                      <span className="sub">open {since(t.tab.openedAt)}</span>
                    </div>
                  ) : <div className="tc-tab empty-tab"><span className="sub">{t.active ? "Ready for guests" : "Switched off"}</span></div>}
                </div>
              );
            })}
          </div>
        )}
      </section>
    </div>
  );
}
