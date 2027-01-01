"use client";
import Link from "@ng/ui/link";
import { useCallback, useEffect, useMemo, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";
import { useHas } from "@ng/ui/parts";

type Value = { scope: string; value: string | null; default: string | null; set: boolean; updatedAt: string | null; updatedBy: string | null };
type Setting = { key: string; group: string; label: string; help: string; kind: string; perCountry: boolean; min: number | null; max: number | null; required: boolean; values: Value[] };
type OutletSetup = { id: number; name: string; countryCode: string; legalName: string | null; taxRegistration: string | null; phone: string | null; onMap: boolean;
  deliveryAreas: number; ownRiderPay: boolean; agreement: boolean; ownPayrollTerms: boolean; missing: string[] };
type Page = { settings: Setting[]; outlets: OutletSetup[]; placeholders: number; missingRequired: number };
type Channel = { id: number; code: string; name: string; countryCode: string; commissionRate: number; commissionTaxRate: number; collectsTax: boolean; active: boolean };

const SCOPE: Record<string, string> = { NP: "Nepal", IN: "India", "": "All countries" };
const unit = (kind: string, scope: string) => kind === "Percent" ? "%" : kind === "Hours" ? "hours" : kind === "Days" ? "days"
  : kind === "Money" || kind === "MoneyList" ? (scope === "NP" ? "Rs" : scope === "IN" ? "₹" : "") : "";
const k = (key: string, scope: string) => `${key}|${scope}`;
const pct = (v: number) => String(Math.round(v * 10000) / 100);

/** Every franchise-wide number the app started with a guess for, in one place. Unsaved values are placeholders. */
export default function SettingsPage() {
  const has = useHas();
  const [page, setPage] = useState<Page | null>(null);
  const [edits, setEdits] = useState<Record<string, string>>({});
  const [channels, setChannels] = useState<Channel[]>([]);
  const [chEdits, setChEdits] = useState<Record<number, { c: string; t: string }>>({});
  const [onlyOpen, setOnlyOpen] = useState(false);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg({ ok: false, text: e instanceof Error ? e.message : String(e) }); };

  const load = useCallback(() => Promise.all([call<Page>("/api/settings").then(setPage), call<Channel[]>("/api/channels").then(setChannels)]).catch(fail), []);
  useEffect(() => { load(); }, [load]);

  const groups = useMemo(() => {
    const m = new Map<string, Setting[]>();
    for (const s of page?.settings ?? []) {
      if (onlyOpen && s.values.every(v => s.required ? !!v.value : v.set)) continue;
      m.set(s.group, [...(m.get(s.group) ?? []), s]);
    }
    return [...m.entries()];
  }, [page, onlyOpen]);
  const dirty = Object.keys(edits).length + Object.keys(chEdits).length;

  async function save() {
    setMsg(null);
    try {
      const values = Object.entries(edits).map(([key, value]) => { const [k2, scope] = key.split("|"); return { key: k2, scope, value }; });
      if (values.length) setPage(await call<Page>("/api/settings", { method: "PUT", body: JSON.stringify({ values }) }));
      for (const [id, e] of Object.entries(chEdits)) {
        const ch = channels.find(c => c.id === Number(id))!;
        await call(`/api/channels/${id}`, { method: "PUT", body: JSON.stringify({ commissionRate: Number(e.c) / 100, commissionTaxRate: Number(e.t) / 100, collectsTax: ch.collectsTax, active: ch.active }) });
      }
      setEdits({}); setChEdits({});
      await load();
      setMsg({ ok: true, text: "Saved. The app uses the new values straight away." });
    } catch (e) { fail(e); }
  }

  return (
    <>
      <PageHead title="Settings" sub="Franchise-wide numbers, and what still needs your real figures."
        help={<>The franchise-wide numbers the app started with. A value nobody has saved yet is a <span className="pill muted">placeholder</span>, our starting guess: replace each one with your real figure, even if it&apos;s the same (saving it confirms it). Empty a number to go back to the starting value. Each outlet&apos;s own details are listed at the bottom.</>} />
      {page && <div className="kpis">
        <div><b className={page.placeholders ? "err" : ""}>{page.placeholders}</b><span>Placeholders left</span></div>
        <div><b className={page.missingRequired ? "err" : ""}>{page.missingRequired}</b><span>Registration numbers missing</span></div>
        <div><b className={page.outlets.some(o => o.missing.length) ? "err" : ""}>{page.outlets.filter(o => o.missing.length).length}</b><span>Outlets with details missing</span></div>
      </div>}
      <div className="filters no-print sticky">
        <div className="chips" style={{ margin: 0 }}>
          <button className={`chip ${!onlyOpen ? "on" : ""}`} onClick={() => setOnlyOpen(false)}>All settings</button>
          <button className={`chip ${onlyOpen ? "on" : ""}`} onClick={() => setOnlyOpen(true)}>Only what&apos;s left to do</button>
        </div>
        <button className={dirty ? "pri" : undefined} disabled={!dirty} onClick={save}>{dirty ? `Save ${dirty} change${dirty === 1 ? "" : "s"}` : "Saved"}</button>
        {dirty > 0 && <button className="linkish" onClick={() => { setEdits({}); setChEdits({}); }}>Undo</button>}
        {msg && <span role="status" className={msg.ok ? "" : "err"}>{msg.text}</span>}
      </div>

      {groups.map(([group, items]) => <section key={group} className="card">
        <h2 style={{ marginTop: 0 }}>{group}</h2>
        <div className="settings-list">
          {items.map(s => <div key={s.key} className="setting">
            <div><b>{s.label}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{s.help}</div></div>
            <div className="setting-values">
              {s.values.map(v => {
                const id = k(s.key, v.scope);
                const val = edits[id] ?? v.value ?? "";
                const status = s.required ? (v.value ? null : "missing") : v.set ? null : "placeholder";
                return <label key={v.scope} className="setting-value">
                  <span className="sub" style={{ margin: 0, fontSize: 12 }}>{s.perCountry ? SCOPE[v.scope] : ""} {status && <span className={`pill ${status === "missing" ? "bad" : "muted"}`}>{status}</span>}</span>
                  <span className="with-unit">
                    {unit(s.kind, v.scope) && s.kind !== "Percent" && s.kind !== "Hours" && s.kind !== "Days" && <i>{unit(s.kind, v.scope)}</i>}
                    <input value={val} inputMode={s.kind === "Text" || s.kind === "MoneyList" ? "text" : "decimal"} aria-label={`${s.label} ${SCOPE[v.scope]}`}
                      placeholder={s.kind === "Text" ? "Not set" : v.default ?? ""} style={{ width: s.kind === "Text" ? 220 : s.kind === "MoneyList" ? 140 : 100 }}
                      onChange={e => setEdits({ ...edits, [id]: e.target.value })} />
                    {(s.kind === "Percent" || s.kind === "Hours" || s.kind === "Days") && <i>{unit(s.kind, v.scope)}</i>}
                  </span>
                  {v.set && v.updatedBy && <span className="sub" style={{ margin: 0, fontSize: 11 }}>by {v.updatedBy}, {new Date(v.updatedAt!).toLocaleDateString("en-IN")}</span>}
                  {!s.required && !v.set && !edits[id] && <button type="button" className="linkish" style={{ fontSize: 12, justifySelf: "start" }}
                    onClick={() => setEdits({ ...edits, [id]: v.value ?? "" })}>Keep this value</button>}
                </label>;
              })}
            </div>
          </div>)}
        </div>
      </section>)}

      {!onlyOpen && channels.length > 0 && <section className="card">
        <h2 style={{ marginTop: 0 }}>Delivery apps</h2>
        <p className="sub">What each app keeps from an order before tax, and the tax it charges on that commission. Use the rates in your contract with each app.</p>
        <table><thead><tr><th>App</th><th>Country</th><th className="num">Commission</th><th className="num">Tax on commission</th></tr></thead>
          <tbody>{channels.map(c => {
            const e = chEdits[c.id] ?? { c: pct(c.commissionRate), t: pct(c.commissionTaxRate) };
            const set = (p: Partial<typeof e>) => setChEdits({ ...chEdits, [c.id]: { ...e, ...p } });
            return <tr key={c.id} style={{ opacity: c.active ? 1 : 0.5 }}><td>{c.name}</td><td>{SCOPE[c.countryCode]}</td>
              <td className="num"><span className="with-unit"><input value={e.c} onChange={x => set({ c: x.target.value })} style={{ width: 70 }} aria-label={`${c.name} commission`} /><i>%</i></span></td>
              <td className="num"><span className="with-unit"><input value={e.t} onChange={x => set({ t: x.target.value })} style={{ width: 70 }} aria-label={`${c.name} tax on commission`} /><i>%</i></span></td></tr>;
          })}</tbody></table>
      </section>}

      {page && <section className="card">
        <h2 style={{ marginTop: 0 }}>Each outlet</h2>
        <p className="sub">Set on the outlet&apos;s own pages: name, tax number, phone and map spot on <Link href="/outlets">Outlets</Link>{has("Online") && <>; delivery areas and fees on <Link href="/areas">Delivery areas</Link>; rider pay on the manager&apos;s phone</>}{has("Franchise") && <>; royalty and fees on <Link href="/royalties">Royalties</Link></>}{has("Staff") && <>; payroll terms on the manager&apos;s phone (or <Link href="/payroll">Payroll</Link>)</>}.</p>
        <div className="scroll"><table>
          <thead><tr><th>Outlet</th><th>Legal name and tax number</th>{has("Online") && <><th className="num">Delivery areas</th><th>Rider pay</th></>}{has("Staff") && <th>Payroll terms</th>}<th>Still missing</th></tr></thead>
          <tbody>{page.outlets.map(o => <tr key={o.id}>
            <td><b>{o.name}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{SCOPE[o.countryCode]}</div></td>
            <td>{o.legalName ?? <span className="sub">–</span>}<div className="sub" style={{ margin: 0, fontSize: 13 }}>{o.taxRegistration ?? "no tax number"}</div></td>
            {has("Online") && <><td className="num">{o.deliveryAreas}</td>
            <td>{o.ownRiderPay ? "Own rates" : <span className="pill muted">country default</span>}</td></>}
            {has("Staff") && <td>{o.ownPayrollTerms ? "Own terms" : <span className="pill muted">placeholder</span>}</td>}
            <td>{o.missing.length ? <span className="err">{o.missing.join(", ")}</span> : "✓ Nothing"}</td>
          </tr>)}</tbody>
        </table></div>
      </section>}
    </>
  );
}
