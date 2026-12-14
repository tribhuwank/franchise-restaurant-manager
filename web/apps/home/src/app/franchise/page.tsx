"use client";
import Link from "@ng/ui/link";
import { useEffect, useState, type ReactNode } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";

type Period = "Week" | "Month" | "Days30";
type Kpi = { value: number | null; change: number | null; basis: string };
type RoyaltyRow = { outletId: number; outlet: string; currency: string; month: string | null; royalty: number; marketing: number; feesAndTax: number;
  collected: number; outstanding: number; outstandingInr: number; pastDue: number; daysLate: number | null; status: string };
type AuditRow = { outletId: number; outlet: string; auditDate: string | null; auditName: string | null; score: number | null; previousScore: number | null;
  criticalFails: number; pass: boolean | null; openActions: number; overdueActions: number; dailyDone: number; dailyTotal: number };
type RankRow = { rank: number; outletId: number; outlet: string; city: string; countryCode: string; franchisee: string; currency: string;
  sales: number; salesInr: number; orders: number; change: number | null; royaltyStatus: string; auditScore: number | null };
type WorkItem = { kind: string; tone: "bad" | "warn"; outletId: number | null; outlet: string | null; text: string; href: string };
type Ops = { period: Period; from: string; to: string; days: number; outletsOpen: number; outletsTrading: number; salesInr: number; salesChange: number | null;
  sameStore: Kpi; averageUnitVolume: Kpi; compliance: Kpi; collectionRate: number | null; outstandingInr: number; pastDueInr: number; pastDueOutlets: number;
  royalties: RoyaltyRow[]; audits: AuditRow[]; ranking: RankRow[]; worklist: WorkItem[]; pipeline: { stage: string; count: number }[];
  openingSoon: number; openedThisYear: number; openComplaints: number; overdueComplaints: number };

const PERIODS: { key: Period; label: string; long: string }[] = [
  { key: "Week", label: "This week", long: "this week" }, { key: "Month", label: "Month to date", long: "month to date" }, { key: "Days30", label: "30 days", long: "30 days" },
];
const STAGE: Record<string, string> = { New: "New", Contacted: "Contacted", Qualified: "Qualified", Applied: "Applied", Approved: "Approved", Agreement: "Agreement", FitOut: "Fit-out" };
const WORK_ICON: Record<string, string> = { Royalty: "Coins", Audit: "ShieldCheck", Actions: "ListChecks", Complaint: "MessageSquareWarning", Lead: "Handshake" };
const ROYALTY_TONE: Record<string, string> = { Current: "ok", Due: "info", "Past due": "bad", "Nothing billed": "", "No agreement": "" };

/** Indian-style short amounts: ₹4.82 L, ₹1.2 Cr. */
const short = (n: number, cur = "INR") => {
  const sym = cur === "NPR" ? "Rs" : "₹";
  const a = Math.abs(n);
  if (a >= 1e7) return `${sym}${(n / 1e7).toFixed(2)} Cr`;
  if (a >= 1e5) return `${sym}${(n / 1e5).toFixed(2)} L`;
  return `${sym}${Math.round(n).toLocaleString("en-IN")}`;
};
const local = (n: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(n).toLocaleString("en-IN")}`;
const signed = (v: number, digits = 1) => `${v >= 0 ? "+" : "−"}${Math.abs(v).toFixed(digits)}`;
const monthName = (iso: string | null) => iso ? new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { month: "short", year: "numeric" }) : "—";
const dayName = (iso: string | null) => iso ? new Date(iso + "T00:00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short" }) : "—";

function Delta({ value, unit, children }: { value: number | null; unit: "%" | "pts"; children?: ReactNode }) {
  if (value === null) return <span className="fo-delta">{children}</span>;
  const shown = unit === "%" ? `${signed(value * 100)}%` : `${signed(value)} pts`;
  const tone = value > 0 ? "up" : value < 0 ? "down" : "";
  return (
    <span className="fo-delta">
      <b className={tone}><Icon name={value > 0 ? "ArrowUp" : value < 0 ? "ArrowDown" : "Minus"} size={14} />{shown}</b> {children}
    </span>
  );
}

/** The franchise owner's view: system sales, same-store growth, sales per outlet, audits, royalties to chase, and the outlet ranking. */
export default function FranchiseOperations() {
  const [period, setPeriod] = useState<Period>("Days30");
  const [d, setD] = useState<Ops | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    call<Ops>(`/api/reports/franchise?period=${period}`)
      .then(x => { if (live) { setD(x); setError(null); } })
      .catch(e => { if (live && !(e instanceof SignedOut)) setError(String((e as Error)?.message ?? e)); });
    return () => { live = false; };
  }, [period]);

  if (error) return <p className="err" role="alert">Can&apos;t load franchise operations: {error}</p>;
  if (!d) return <p className="sub">Loading…</p>;

  const label = PERIODS.find(p => p.key === d.period)!.long;
  const collection = d.collectionRate === null ? null : Math.round(d.collectionRate * 1000) / 10;
  const failed = d.audits.filter(a => a.pass === false).length;
  const pipelineTotal = d.pipeline.reduce((a, s) => a + s.count, 0);
  const pipelineMax = Math.max(1, ...d.pipeline.map(s => s.count));

  return (
    <div className="dash fo">
      <div className="dash-head">
        <div>
          <h1>Franchise operations</h1>
          <p className="fo-headline">
            <b>{d.outletsOpen}</b> outlets open <i>·</i> <b>{short(d.salesInr)}</b> system sales ({label}) <i>·</i>{" "}
            {collection === null ? <span className="muted">no royalties billed yet</span> : <><b className={collection >= 90 ? "up" : "down"}>{collection}%</b> royalty collection</>}
          </p>
        </div>
        <div className="seg compact" role="group" aria-label="Period">
          {PERIODS.map(p => <button key={p.key} type="button" aria-pressed={p.key === period} onClick={() => setPeriod(p.key)}>{p.label}</button>)}
        </div>
      </div>

      <div className="fo-kpis">
        <section className="fo-kpi">
          <h2>System sales</h2>
          <b>{short(d.salesInr)}</b>
          <Delta value={d.salesChange} unit="%">{d.salesChange === null ? "nothing to compare yet" : `vs the ${d.days} days before`}</Delta>
        </section>
        <section className="fo-kpi">
          <h2>Same-store sales</h2>
          <b>{d.sameStore.value === null ? "—" : `${signed(d.sameStore.value * 100)}%`}</b>
          <span className="fo-delta" title={d.sameStore.basis}>{d.sameStore.basis}</span>
        </section>
        <section className="fo-kpi">
          <h2>Average unit volume</h2>
          <b>{d.averageUnitVolume.value === null ? "—" : short(d.averageUnitVolume.value)}</b>
          <Delta value={d.averageUnitVolume.change} unit="%">per outlet / month</Delta>
        </section>
        <section className="fo-kpi">
          <h2>Compliance score</h2>
          <b>{d.compliance.value === null ? "—" : d.compliance.value.toFixed(1)}</b>
          <Delta value={d.compliance.change} unit="pts">{d.compliance.change === null ? d.compliance.basis : "vs the audit before"}</Delta>
        </section>
      </div>

      <div className="fo-grid">
        <div className="fo-main">
          <div className="fo-pair">
            <section className="panel">
              <div className="panel-head">
                <h2 className="fo-cap">Royalties &amp; fees</h2>
                <span className="fo-note">{d.outstandingInr > 0
                  ? <><b className="down">{short(d.outstandingInr)}</b> outstanding · {d.royalties.filter(r => r.outstanding > 0).length} outlets</>
                  : "Nothing outstanding"}</span>
              </div>
              {d.royalties.length === 0 ? <p className="empty">No franchise agreements yet.</p> : (
                <div className="table-wrap"><table className="plain fo-table">
                  <thead><tr><th>Outlet</th><th className="num">Royalty</th><th className="num">Mkt fund</th><th className="num">Collected</th><th className="num">Outstanding</th><th className="num">Days late</th></tr></thead>
                  <tbody>{d.royalties.map(r => (
                    <tr key={r.outletId}>
                      <td><b>{r.outlet}</b><small>{monthName(r.month)}</small></td>
                      <td className="num">{local(r.royalty, r.currency)}</td>
                      <td className="num">{local(r.marketing, r.currency)}</td>
                      <td className="num">{local(r.collected, r.currency)}</td>
                      <td className={`num ${r.pastDue > 0 ? "down" : r.outstanding > 0 ? "" : "up"}`}>{local(r.outstanding, r.currency)}</td>
                      <td className={`num ${r.daysLate ? (r.daysLate > 14 ? "down" : "warn-text") : "muted"}`}>{r.daysLate ?? "—"}</td>
                    </tr>
                  ))}</tbody>
                </table></div>
              )}
              <p className="fo-foot">Latest month billed. Collected is the last 12 months. Statements are late 15 days after they are issued. <Link href="/royalties">Open royalties</Link></p>
            </section>

            <section className="panel">
              <div className="panel-head">
                <h2 className="fo-cap">Compliance &amp; audit</h2>
                <span className="fo-note">{failed > 0 ? <><b className="down">{failed}</b> failed</> : "Pass mark 80, no critical fails"}</span>
              </div>
              <div className="table-wrap"><table className="plain fo-table">
                <thead><tr><th>Outlet</th><th>Audit</th><th className="num">Score</th><th>Result</th></tr></thead>
                <tbody>{d.audits.map(a => (
                  <tr key={a.outletId}>
                    <td><b>{a.outlet}</b><small>{a.overdueActions > 0 ? <span className="down">{a.overdueActions} fix{a.overdueActions === 1 ? "" : "es"} overdue</span>
                      : a.openActions > 0 ? `${a.openActions} to put right` : a.dailyTotal > 0 ? `Checklists ${a.dailyDone}/${a.dailyTotal} today` : "Nothing to put right"}</small></td>
                    <td className="nowrap">{dayName(a.auditDate)}</td>
                    <td className={`num fo-score ${a.score === null ? "muted" : a.score >= 80 ? "up" : "down"}`}>{a.score ?? "—"}</td>
                    <td>{a.pass === null ? <span className="badge">Not yet</span> : a.pass
                      ? <span className="badge ok" title="Passed">Pass</span> : <span className="badge bad" title={a.criticalFails ? `${a.criticalFails} critical` : "Below 80"}>Fail</span>}</td>
                  </tr>
                ))}</tbody>
              </table></div>
              <p className="fo-foot">Latest completed audit at each outlet. <Link href="/operations">Open operations</Link></p>
            </section>
          </div>

          <section className="panel">
            <div className="panel-head">
              <h2 className="fo-cap">Outlet performance ranking</h2>
              <span className="fo-note">Sales {label}, all outlets in rupees (NPR at 1.6)</span>
            </div>
            <div className="table-wrap"><table className="plain fo-table">
              <thead><tr><th>Rank</th><th>Outlet</th><th>Franchisee</th><th>Region</th><th className="num">Sales</th><th className="num">Change</th><th className="num">Audit</th><th>Royalty</th></tr></thead>
              <tbody>{d.ranking.map(r => (
                <tr key={r.outletId}>
                  <td className={`fo-rank ${r.rank <= 3 && r.salesInr > 0 ? "up" : r.rank === d.ranking.length && d.ranking.length > 3 ? "down" : ""}`}>{r.rank}</td>
                  <td><b>{r.outlet}</b></td>
                  <td className="fo-who">{r.franchisee}</td>
                  <td className="nowrap">{r.city}, {r.countryCode === "NP" ? "Nepal" : "India"}</td>
                  <td className="num"><b>{local(r.sales, r.currency)}</b>{r.currency !== "INR" && <small>{money(r.salesInr)}</small>}</td>
                  <td className={`num ${r.change === null ? "muted" : r.change >= 0 ? "up" : "down"}`}>{r.change === null ? "—" : `${signed(r.change * 100, 0)}%`}</td>
                  <td className={`num ${r.auditScore === null ? "muted" : r.auditScore >= 80 ? "up" : "down"}`}>{r.auditScore ?? "—"}</td>
                  <td><span className={`badge ${ROYALTY_TONE[r.royaltyStatus] ?? ""}`}>{r.royaltyStatus}</span></td>
                </tr>
              ))}</tbody>
            </table></div>
          </section>
        </div>

        <aside className="fo-rail">
          <section className="panel fo-collect">
            <div className="target-top"><h2 className="fo-cap">Royalty collection</h2><b className={collection !== null && collection < 90 ? "down" : "up"}>{collection === null ? "—" : `${collection}%`}</b></div>
            <div className="progress thin" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={collection ?? 0} aria-label="Royalty collection">
              <i style={{ width: `${Math.min(100, collection ?? 0)}%` }} />
            </div>
            <p className="fo-foot"><span className="fo-dot" />{d.pastDueInr > 0 ? `${short(d.pastDueInr)} past due · ${d.pastDueOutlets} outlet${d.pastDueOutlets === 1 ? "" : "s"}` : "Nothing past due"}<br />Share paid of statements that fell due in the last 12 months.</p>
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Worklist</h2>{d.worklist.length > 0 && <span className="fo-count">{d.worklist.length}</span>}</div>
            {d.worklist.length === 0 ? <p className="empty">Nothing to chase. 🎉</p> : (
              <ul className="fo-work">
                {d.worklist.map((w, i) => (
                  <li key={i} className={w.tone}>
                    <Icon name={WORK_ICON[w.kind] ?? "Flag"} size={16} />
                    <Link href={w.href}>{w.outlet && <b>{w.outlet}</b>}<span>{w.text}</span></Link>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Openings pipeline</h2><span className="fo-note">{d.openingSoon} opening soon</span></div>
            {pipelineTotal === 0 ? <p className="fo-foot">No franchise enquiries in progress.</p> : (
              <div className="fo-stages">
                {d.pipeline.map(s => (
                  <div key={s.stage} className="bar-row"><span>{STAGE[s.stage] ?? s.stage}</span><i style={{ width: `${(s.count / pipelineMax) * 100}%`, opacity: s.count ? 1 : 0.25 }} /><b>{s.count}</b></div>
                ))}
              </div>
            )}
            <p className="fo-foot">{d.openedThisYear} opened in the last 12 months. <Link href="/franchise-sales">Open franchise sales</Link></p>
          </section>

          <section className="panel">
            <div className="panel-head"><h2 className="fo-cap">Customer complaints</h2><Icon name="LifeBuoy" size={18} /></div>
            <div className="fo-mini">
              <div><b>{d.openComplaints}</b><span>Open</span></div>
              <div><b className={d.overdueComplaints ? "down" : ""}>{d.overdueComplaints}</b><span>Past target</span></div>
            </div>
            <p className="fo-foot"><Link href="/complaints">Open complaints</Link></p>
          </section>
        </aside>
      </div>
    </div>
  );
}
