"use client";
import { BrandName } from "@ng/ui/brand-boot";
import Link from "@ng/ui/link";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Row = { id: number; name: string; phone: string; countryCode: string; city: string; companyName: string | null; source: string; stage: string; owner: string | null;
  nextStep: string | null; nextStepDue: string | null; followUpDue: boolean; daysInStage: number; franchiseFee: number | null; currency: string; feePaid: boolean;
  targetOpenDate: string | null; outletId: number | null; createdAt: string };
type Page = { leads: Row[]; stages: { stage: string; count: number }[]; open: number; newThisMonth: number; followUpsDue: number; openedThisYear: number;
  feesReceivedInr: number; conversionPercent: number | null; people: { id: number; name: string }[] };
type Terms = { royaltyRate: number; marketingRate: number; monthlyFee: number; feeTaxRate: number };
type Lead = { id: number; name: string; phone: string; email: string | null; countryCode: string; currency: string; city: string; area: string | null; investment: string | null;
  experience: string | null; message: string | null; source: string; stage: string; lostReason: string | null; ownerUserId: number | null; nextStep: string | null;
  nextStepDue: string | null; companyName: string | null; franchiseFee: number | null; feeTax: number | null; feePaidAt: string | null; feeReference: string | null;
  royaltyRate: number | null; marketingRate: number | null; monthlyFee: number | null; defaults: Terms; agreementSignedOn: string | null; targetOpenDate: string | null;
  outletId: number | null; outletName: string | null; createdAt: string; stageChangedAt: string; missing: string[];
  events: { at: string; by: string | null; kind: string; text: string }[] };

const STAGES = ["New", "Contacted", "Qualified", "Applied", "Approved", "Agreement", "FitOut", "Opened"];
const LABEL: Record<string, string> = { New: "New enquiry", Contacted: "Contacted", Qualified: "Qualified", Applied: "Applied", Approved: "Approved",
  Agreement: "Agreement", FitOut: "Fit-out", Opened: "Opened", Lost: "Lost" };
const money = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${v.toLocaleString("en-IN", { maximumFractionDigits: 0 })}`;
const day = (s: string) => new Date(s).toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric" });
const when = (s: string) => new Date(s).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
const pct = (v: number | null) => (v === null ? "" : String(Math.round(v * 10000) / 100));
const blank = { name: "", phone: "", countryCode: "NP", city: "", source: "Phone", investment: "", message: "" };

type Form = { name: string; phone: string; email: string; city: string; area: string; investment: string; experience: string; companyName: string; ownerUserId: string;
  nextStep: string; nextStepDue: string; franchiseFee: string; royaltyRate: string; marketingRate: string; monthlyFee: string; agreementSignedOn: string; targetOpenDate: string };
const toForm = (l: Lead): Form => ({
  name: l.name, phone: l.phone, email: l.email ?? "", city: l.city, area: l.area ?? "", investment: l.investment ?? "", experience: l.experience ?? "",
  companyName: l.companyName ?? "", ownerUserId: l.ownerUserId ? String(l.ownerUserId) : "", nextStep: l.nextStep ?? "", nextStepDue: l.nextStepDue ?? "",
  franchiseFee: l.franchiseFee === null ? "" : String(l.franchiseFee), royaltyRate: pct(l.royaltyRate), marketingRate: pct(l.marketingRate),
  monthlyFee: l.monthlyFee === null ? "" : String(l.monthlyFee), agreementSignedOn: l.agreementSignedOn ?? "", targetOpenDate: l.targetOpenDate ?? "",
});
const num = (s: string) => (s.trim() === "" ? null : Number(s));
const rate = (s: string) => (s.trim() === "" ? null : Number(s) / 100);

/** Franchise sales: everyone who wants to open a <BrandName />, from the first enquiry to a new outlet in the system. */
export default function FranchiseSalesPage() {
  const [page, setPage] = useState<Page | null>(null);
  const [filter, setFilter] = useState("open");
  const [q, setQ] = useState("");
  const [id, setId] = useState<number | null>(null);
  const [lead, setLead] = useState<Lead | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [note, setNote] = useState("");
  const [fee, setFee] = useState({ reference: "", paidOn: "" });
  const [open, setOpen] = useState({ name: "", region: "", address: "", phone: "", latitude: "", longitude: "", dailyTarget: "", lead: 0 });
  const [adding, setAdding] = useState<typeof blank | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };

  const load = useCallback(() => call<Page>(`/api/franchise-leads?stage=${filter}&q=${encodeURIComponent(q)}`).then(p => {
    setPage(p); setId(cur => cur ?? p.leads[0]?.id ?? null);
  }).catch(fail), [filter, q]);
  useEffect(() => { load(); }, [load]);
  const show = (l: Lead) => { setLead(l); setForm(toForm(l)); setOpen(o => (o.name && o.lead === l.id ? o : { name: l.city, region: "", address: l.area ?? "", phone: "", latitude: "", longitude: "", dailyTarget: "", lead: l.id })); };
  useEffect(() => { if (id !== null) call<Lead>(`/api/franchise-leads/${id}`).then(show).catch(fail); }, [id]);

  async function act(path: string, body: unknown, done: string, method = "POST") {
    setMsg(null);
    try { show(await call<Lead>(path, { method, body: JSON.stringify(body) })); setMsg(done); load(); return true; }
    catch (e) { fail(e); return false; }
  }
  function save(e: FormEvent) {
    e.preventDefault();
    if (!lead || !form) return;
    act(`/api/franchise-leads/${lead.id}`, { ...form, email: form.email || null, area: form.area || null, investment: form.investment || null, experience: form.experience || null,
      companyName: form.companyName || null, ownerUserId: form.ownerUserId ? Number(form.ownerUserId) : null, nextStep: form.nextStep || null, nextStepDue: form.nextStepDue || null,
      franchiseFee: num(form.franchiseFee), royaltyRate: rate(form.royaltyRate), marketingRate: rate(form.marketingRate), monthlyFee: num(form.monthlyFee),
      agreementSignedOn: form.agreementSignedOn || null, targetOpenDate: form.targetOpenDate || null }, "Saved.", "PUT");
  }
  async function add(e: FormEvent) {
    e.preventDefault();
    if (!adding) return;
    setMsg(null);
    try {
      const l = await call<Lead>("/api/franchise-leads", { method: "POST", body: JSON.stringify({ ...adding, investment: adding.investment || null, message: adding.message || null }) });
      setAdding(null); setFilter("open"); setId(l.id); show(l); load();
    } catch (err) { fail(err); }
  }

  const next = lead && lead.stage !== "Lost" && lead.stage !== "FitOut" && lead.stage !== "Opened" ? STAGES[STAGES.indexOf(lead.stage) + 1] : null;
  const set = (k: keyof Form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => form && setForm({ ...form, [k]: e.target.value });
  const counts = Object.fromEntries((page?.stages ?? []).map(s => [s.stage, s.count]));

  return (
    <>
      <PageHead title="Franchise sales" sub={<>People who want to open a <BrandName />, from enquiry to opening.</>}
        help={<>People who want to open a <BrandName />: website enquiries arrive here as new leads. Move each one along, record the franchise fee (booked to 4510 with tax in head office&apos;s books), and when fit-out is done, &ldquo;Open the outlet&rdquo; sets it up with its franchise terms, tables, delivery areas, stock list and onboarding checklist.</>} />
      {page && <div className="kpis">
        <div><b>{page.open}</b><span>Open leads</span></div>
        <div><b>{page.newThisMonth}</b><span>New this month</span></div>
        <div><b className={page.followUpsDue ? "err" : ""}>{page.followUpsDue}</b><span>Follow-ups due</span></div>
        <div><b>{page.openedThisYear}</b><span>Opened this year</span></div>
        <div><b>{money(page.feesReceivedInr, "INR")}</b><span>Franchise fees received</span></div>
        <div><b>{page.conversionPercent === null ? "–" : `${page.conversionPercent}%`}</b><span>Closed leads that opened</span></div>
      </div>}

      <div className="pipeline" role="tablist" aria-label="Stages">
        {[...STAGES, "Lost"].map(s => (
          <button key={s} role="tab" aria-selected={filter === s} className={`stage ${filter === s ? "on" : ""} ${s === "Lost" ? "lost" : ""}`} onClick={() => { setFilter(s); setId(null); }}>
            <b>{counts[s] ?? 0}</b><span>{LABEL[s]}</span>
          </button>
        ))}
      </div>
      <div className="filters">
        <div className="chips">
          {[["open", "All open"], ["due", "Follow-ups due"], ["all", "Everyone"]].map(([k, t]) =>
            <button key={k} type="button" className={`chip ${filter === k ? "on" : ""}`} onClick={() => { setFilter(k); setId(null); }}>{t}</button>)}
        </div>
        <label>Search<input value={q} onChange={e => setQ(e.target.value)} placeholder="Name, phone, city, company" /></label>
        <button type="button" onClick={() => setAdding(adding ? null : blank)}>{adding ? "Close" : "Add a lead"}</button>
      </div>
      {adding && <form className="card filters" onSubmit={add}>
        <label>Name<input required value={adding.name} onChange={e => setAdding({ ...adding, name: e.target.value })} /></label>
        <label>Mobile<input required inputMode="tel" value={adding.phone} onChange={e => setAdding({ ...adding, phone: e.target.value })} /></label>
        <label>Country<select value={adding.countryCode} onChange={e => setAdding({ ...adding, countryCode: e.target.value })}><option value="NP">Nepal</option><option value="IN">India</option></select></label>
        <label>City<input required value={adding.city} onChange={e => setAdding({ ...adding, city: e.target.value })} /></label>
        <label>Came from<select value={adding.source} onChange={e => setAdding({ ...adding, source: e.target.value })}>
          {["Phone", "WalkIn", "Referral", "Event", "Other"].map(s => <option key={s} value={s}>{s === "WalkIn" ? "Walk-in" : s}</option>)}</select></label>
        <label>Can invest<input value={adding.investment} onChange={e => setAdding({ ...adding, investment: e.target.value })} placeholder="e.g. 60 lakh" /></label>
        <button className="pri">Add</button>
      </form>}
      {msg && <p role="status">{msg}</p>}

      <div className="split">
        <div className="scroll"><table>
          <thead><tr><th>Lead</th><th>Stage</th><th>Next step</th><th className="num">Days in stage</th><th className="num">Fee</th></tr></thead>
          <tbody>
            {page?.leads.length === 0 && <tr><td colSpan={5} className="sub">No leads here.</td></tr>}
            {page?.leads.map(l => (
              <tr key={l.id} className={`pick ${l.id === id ? "on" : ""}`} onClick={() => setId(l.id)}>
                <td><b>{l.name}</b><div className="sub" style={{ margin: 0, fontSize: 13 }}>{l.city}, {l.countryCode === "NP" ? "Nepal" : "India"}{l.companyName ? ` · ${l.companyName}` : ""}{l.owner ? ` · ${l.owner}` : ""}</div></td>
                <td><span className={`pill ${l.stage === "Lost" ? "muted" : ""}`}>{LABEL[l.stage]}</span></td>
                <td>{l.nextStep ?? <span className="sub">–</span>}{l.nextStepDue && <div className={l.followUpDue ? "err" : "sub"} style={{ margin: 0, fontSize: 13 }}>{l.followUpDue ? "Due " : "By "}{day(l.nextStepDue)}</div>}</td>
                <td className="num">{l.daysInStage}</td>
                <td className="num">{l.franchiseFee === null ? "–" : money(l.franchiseFee, l.currency)}{l.franchiseFee !== null && <div className="sub" style={{ margin: 0, fontSize: 13 }}>{l.feePaid ? "Paid" : "Not paid"}</div>}</td>
              </tr>
            ))}
          </tbody>
        </table></div>

        {lead && form && <div className="card lead">
          <div style={{ display: "flex", justifyContent: "space-between", gap: 12, alignItems: "start" }}>
            <div><h2 style={{ margin: 0 }}>{lead.name}</h2>
              <div className="sub" style={{ margin: 0 }}>{lead.phone}{lead.email ? ` · ${lead.email}` : ""} · from {lead.source === "WalkIn" ? "walk-in" : lead.source.toLowerCase()}, {day(lead.createdAt)}</div></div>
            <span className="pill">{LABEL[lead.stage]}</span>
          </div>
          {lead.message && <p style={{ fontStyle: "italic" }}>&ldquo;{lead.message}&rdquo;</p>}
          {lead.stage === "Lost" && <p className="err">Lost: {lead.lostReason}</p>}
          {lead.stage === "Opened" && lead.outletId && <p>Opened as <b>{lead.outletName}</b>. Next: add its manager on <Link href="/users">Users</Link>, check <Link href="/outlets">Outlets</Link> and follow the onboarding list on <Link href="/operations">Operations</Link>.</p>}

          {next && <div className="next">
            <button onClick={() => act(`/api/franchise-leads/${lead.id}/stage`, { stage: next }, `Moved to ${LABEL[next]}.`)} disabled={lead.missing.length > 0}>Move to {LABEL[next]} →</button>
            {lead.missing.length > 0 && <span className="sub" style={{ margin: 0 }}>First fill in: {lead.missing.join(", ")}</span>}
          </div>}
          {lead.stage !== "Opened" && <div className="filters">
            <label>Or set stage<select value={lead.stage} onChange={e => {
              const s = e.target.value;
              if (s === "Lost") { const why = window.prompt("Why was this lead lost?"); if (why) act(`/api/franchise-leads/${lead.id}/stage`, { stage: s, note: why }, "Marked lost."); }
              else act(`/api/franchise-leads/${lead.id}/stage`, { stage: s }, `Moved to ${LABEL[s]}.`);
            }}>{[...STAGES.filter(s => s !== "Opened"), "Lost"].map(s => <option key={s} value={s}>{LABEL[s]}</option>)}</select></label>
          </div>}

          {lead.stage === "FitOut" && <form className="card-lite" onSubmit={e => { e.preventDefault(); act(`/api/franchise-leads/${lead.id}/open`, { name: open.name, region: open.region || null,
            address: open.address || null, phone: open.phone || null, latitude: num(open.latitude), longitude: num(open.longitude), dailyTarget: Number(open.dailyTarget) || 0 }, "Outlet set up."); }}>
            <h3 style={{ marginTop: 0 }}>Open the outlet</h3>
            <div className="filters">
              <label>Outlet name<input required value={open.name} onChange={e => setOpen({ ...open, name: e.target.value })} /></label>
              <label>{lead.countryCode === "NP" ? "Province" : "State"}<input value={open.region} onChange={e => setOpen({ ...open, region: e.target.value })} /></label>
              <label>Address<input value={open.address} onChange={e => setOpen({ ...open, address: e.target.value })} /></label>
              <label>Outlet phone<input value={open.phone} onChange={e => setOpen({ ...open, phone: e.target.value })} /></label>
              <label>Latitude<input value={open.latitude} onChange={e => setOpen({ ...open, latitude: e.target.value })} style={{ width: 110 }} /></label>
              <label>Longitude<input value={open.longitude} onChange={e => setOpen({ ...open, longitude: e.target.value })} style={{ width: 110 }} /></label>
              <label>Daily sales target ({lead.currency})<input inputMode="numeric" value={open.dailyTarget} onChange={e => setOpen({ ...open, dailyTarget: e.target.value })} /></label>
            </div>
            <p className="sub" style={{ marginBottom: 8 }}>Website orders, bookings and automatic reordering start switched off; the manager turns them on when ready.</p>
            <button className="pri">Open the outlet</button>
          </form>}

          <form onSubmit={save}>
            <h3>Details</h3>
            <div className="filters">
              <label>Name<input value={form.name} onChange={set("name")} /></label>
              <label>Mobile<input value={form.phone} onChange={set("phone")} /></label>
              <label>Email<input value={form.email} onChange={set("email")} /></label>
              <label>City<input value={form.city} onChange={set("city")} /></label>
              <label>Area<input value={form.area} onChange={set("area")} /></label>
              <label>Can invest<input value={form.investment} onChange={set("investment")} /></label>
              <label style={{ flexBasis: "100%" }}>Experience<input value={form.experience} onChange={set("experience")} /></label>
              <label>Looked after by<select value={form.ownerUserId} onChange={set("ownerUserId")}><option value="">Nobody yet</option>
                {page?.people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
              <label>Next step<input value={form.nextStep} onChange={set("nextStep")} placeholder="e.g. Visit the site" /></label>
              <label>By<input type="date" value={form.nextStepDue} onChange={set("nextStepDue")} /></label>
            </div>
            <h3>Agreement</h3>
            <div className="filters">
              <label>Company signing<input value={form.companyName} onChange={set("companyName")} /></label>
              <label>Franchise fee ({lead.currency}, before tax)<input inputMode="numeric" value={form.franchiseFee} onChange={set("franchiseFee")} disabled={!!lead.feePaidAt} /></label>
              <label>Royalty %<input inputMode="decimal" value={form.royaltyRate} onChange={set("royaltyRate")} placeholder={pct(lead.defaults.royaltyRate)} style={{ width: 90 }} /></label>
              <label>Marketing %<input inputMode="decimal" value={form.marketingRate} onChange={set("marketingRate")} placeholder={pct(lead.defaults.marketingRate)} style={{ width: 90 }} /></label>
              <label>Monthly fee<input inputMode="numeric" value={form.monthlyFee} onChange={set("monthlyFee")} placeholder={String(lead.defaults.monthlyFee)} style={{ width: 110 }} /></label>
              <label>Signed on<input type="date" value={form.agreementSignedOn} onChange={set("agreementSignedOn")} /></label>
              <label>Target opening<input type="date" value={form.targetOpenDate} onChange={set("targetOpenDate")} /></label>
            </div>
            <p className="sub" style={{ marginBottom: 8 }}>Empty terms use the starting values from <Link href="/settings">Settings</Link> (New franchisee terms).</p>
            <button className="pri">Save</button>
          </form>

          {lead.franchiseFee !== null && <div className="card-lite">
            <b>Franchise fee: {money(lead.franchiseFee + (lead.feeTax ?? 0), lead.currency)}</b> <span className="sub">({money(lead.franchiseFee, lead.currency)} + {Math.round(lead.defaults.feeTaxRate * 100)}% {lead.countryCode === "NP" ? "VAT" : "GST"})</span>
            {lead.feePaidAt ? <p style={{ margin: "6px 0 0" }}>✓ Paid {day(lead.feePaidAt)}{lead.feeReference ? `, ref ${lead.feeReference}` : ""}</p>
              : lead.stage !== "Lost" && <form className="filters" style={{ margin: "8px 0 0" }} onSubmit={e => { e.preventDefault(); act(`/api/franchise-leads/${lead.id}/fee-paid`, { reference: fee.reference || null, paidOn: fee.paidOn || null }, "Fee recorded."); }}>
                <label>Bank reference<input value={fee.reference} onChange={e => setFee({ ...fee, reference: e.target.value })} /></label>
                <label>Paid on<input type="date" value={fee.paidOn} onChange={e => setFee({ ...fee, paidOn: e.target.value })} /></label>
                <button className="pri">Record payment</button>
              </form>}
          </div>}

          <h3>History</h3>
          <form className="filters" onSubmit={e => { e.preventDefault(); act(`/api/franchise-leads/${lead.id}/notes`, { text: note }, "Note added.").then(ok => ok && setNote("")); }}>
            <label style={{ flex: 1 }}>Add a note<input value={note} onChange={e => setNote(e.target.value)} placeholder="Called, sent the brochure…" /></label>
            <button className="pri" disabled={!note.trim()}>Add</button>
          </form>
          <ol className="timeline">
            {[...lead.events].reverse().map((ev, i) => <li key={i} className={ev.kind}><span className="sub">{when(ev.at)}{ev.by ? ` · ${ev.by}` : ""}</span><div>{ev.text}</div></li>)}
          </ol>
        </div>}
      </div>
    </>
  );
}
