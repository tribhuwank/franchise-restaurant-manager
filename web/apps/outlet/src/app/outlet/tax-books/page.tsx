"use client";
import { useState } from "react";
import { call, download } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money2, PageHead, Pill, Tabs, Toggle, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Row = { date: string; miti: string | null; number: string; againstNumber: string | null; buyerName: string | null; buyerTaxId: string | null; total: number; taxable: number; tax: number;
  reason: string | null; cancelled: boolean; sync: string | null };
type Book = { sellerTaxId: string | null; currency: string; taxName: string; from: string; to: string; fromMiti: string | null; toMiti: string | null; rows: Row[];
  total: number; taxable: number; tax: number; salesWithoutInvoice: number; salesWithoutInvoiceTotal: number };
type Cbms = { available: boolean; on: boolean; user: string | null; since: string | null; sent: number; waiting: number; failing: number; lastError: string | null; lastSentAt: string | null };
type BillingLink = { available: boolean; on: boolean; url: string | null; branch: string | null; company: string | null; pan: string | null; waiting: number | null; notAccepted: number | null; problem: string | null; creditNotesWaiting: number };
const TABS = ["Sales", "Returns", "Cancelled"] as const;

/** The registers an accountant files VAT or GST from, and sending bills to Nepal's tax department. */
export default function TaxBooksPage() {
  const { outletId: id, outlet, unlinked } = useOutletScope();
  const [tab, setTab] = useState<(typeof TABS)[number]>("Sales");
  const [range, setRange] = useState<{ from: string; to: string } | null>(null);
  const toast = useToast();
  const q = range ? `?from=${range.from}&to=${range.to}` : "";
  const book = useLoad<Book>(id ? `/api/outlets/${id}/tax-books/${tab.toLowerCase()}${q}` : null);
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const b = book.data;
  if (!id || !b) return book.error ? <p className="err">{book.error}</p> : <Loading what="Loading the books" />;
  const nepal = outlet?.countryCode !== "IN", pan = nepal ? "PAN" : "GSTIN";
  const undone = tab === "Sales" ? b.rows.filter(r => r.cancelled) : [];
  const sum = (rows: Row[], k: "total" | "tax") => rows.reduce((t, r) => t + r[k], 0);
  const save = (name: string) => download(`/api/outlets/${id}/tax-books/${name}/csv?from=${b.from}&to=${b.to}`, `${name}-${b.from}-to-${b.to}.csv`).catch(toast.fail);
  const pick = (part: Partial<{ from: string; to: string }>) => { const next = { from: b.from, to: b.to, ...part }; if (next.from && next.to && next.from <= next.to) setRange(next); };

  return (
    <>
      <PageHead title="Tax books" sub={`Tax invoices, credit notes and cancelled invoices, ready for your accountant to file ${b.taxName}.`}>
        <Tabs tabs={TABS} value={tab} onChange={setTab} label="Books" />
      </PageHead>
      {!b.sellerTaxId && <p className="err">This outlet has no {pan} yet, so it can&apos;t issue tax invoices. Head office adds it under Outlets.</p>}
      <div className="o-kpis">
        <div><span>{tab === "Sales" ? "Invoiced" : tab === "Returns" ? "Given back" : "Cancelled"}</span><b>{money2(b.total, b.currency)}</b><small>{b.rows.length} {tab === "Returns" ? "credit notes" : "invoices"}</small></div>
        <div><span>Before {b.taxName}</span><b>{money2(b.taxable, b.currency)}</b></div>
        <div><span>{b.taxName}</span><b>{money2(b.tax, b.currency)}</b></div>
      </div>
      {undone.length > 0 && <p className="sub">These totals still count {undone.length} invoice{undone.length > 1 ? "s" : ""} cancelled later ({money2(sum(undone, "total"), b.currency)}, {b.taxName} {money2(sum(undone, "tax"), b.currency)}). Take off what&apos;s under Returns and Cancelled when you file.</p>}
      {tab === "Sales" && b.salesWithoutInvoice > 0 && <p className="sub"><Icon name="TriangleAlert" size={15} /> {b.salesWithoutInvoice} paid bill{b.salesWithoutInvoice > 1 ? "s" : ""} ({money2(b.salesWithoutInvoiceTotal, b.currency)}) in these dates
        {b.salesWithoutInvoice > 1 ? " have" : " has"} no tax invoice, so {b.salesWithoutInvoice > 1 ? "they aren't" : "it isn't"} in this book. Make one from Bills &amp; cash if your accountant needs it.</p>}
      <section className="o-card">
        <div className="o-card-head">
          <div><h2>{b.fromMiti && b.toMiti ? `${b.fromMiti} to ${b.toMiti}` : `${b.from} to ${b.to}`}</h2>{b.fromMiti && <p>{b.from} to {b.to}. Opens on the current Nepali month.</p>}</div>
          <div className="o-head-actions">
            <input type="date" className="o-input" style={{ width: 150 }} value={b.from} max={b.to} onChange={e => pick({ from: e.target.value })} aria-label="From" />
            <input type="date" className="o-input" style={{ width: 150 }} value={b.to} min={b.from} onChange={e => pick({ to: e.target.value })} aria-label="To" />
            <button type="button" className="o-btn" onClick={() => save(tab.toLowerCase())}><Icon name="Download" size={16} />This book (CSV)</button>
            {nepal && <button type="button" className="o-btn" onClick={() => save("all-bills")}><Icon name="Download" size={16} />All bills, tax-office columns</button>}
          </div>
        </div>
        {b.rows.length === 0 ? <Empty icon="FileText" title="Nothing in these dates">{tab === "Sales" ? "Tax invoices appear here once they're made from a bill." : "Good: nothing to report."}</Empty> : (
          <div className="o-scroll"><table className="o-table">
            <thead><tr><th>Date</th><th>Number</th><th>Buyer</th><th className="num">Before {b.taxName}</th><th className="num">{b.taxName}</th><th className="num">Total</th></tr></thead>
            <tbody>{b.rows.map(r => (
              <tr key={r.number} style={r.cancelled && tab === "Sales" ? { opacity: .6 } : undefined}>
                <td>{r.miti ?? r.date}{r.miti && <small>{r.date}</small>}</td>
                <td><b>{r.number}</b>{r.againstNumber && <small>for {r.againstNumber}</small>}{r.cancelled && tab === "Sales" && <> <Pill tone="bad">Cancelled</Pill></>}
                  {r.sync && <> <Pill tone={r.sync === "Sent" ? "ok" : r.sync === "Not sent" ? "bad" : "mute"}>{r.sync === "Sent" ? "Sent to tax office" : r.sync === "Not sent" ? "Not accepted yet" : "Waiting to send"}</Pill></>}
                  {r.reason && <small>{r.reason}</small>}</td>
                <td>{r.buyerName ?? "Walk-in"}{r.buyerTaxId && <small>{pan} {r.buyerTaxId}</small>}</td>
                <td className="num">{money2(r.taxable, b.currency)}</td><td className="num">{money2(r.tax, b.currency)}</td><td className="num"><b>{money2(r.total, b.currency)}</b></td>
              </tr>))}</tbody>
          </table></div>
        )}
        <p className="sub" style={{ fontSize: 12.5, marginTop: 12 }}>Issued invoices and credit notes can&apos;t be edited or deleted, only cancelled with a reason. Purchases aren&apos;t in these books.</p>
      </section>
      {nepal && <BillingCard key={id} outletId={id} toast={toast} />}
      {toast.node}
    </>
  );
}

/** Tax invoices made by the separate billing program on a server in Nepal. An outlet not connected to it can still send its own bills to the department. */
function BillingCard({ outletId, toast }: { outletId: number; toast: ReturnType<typeof useToast> }) {
  const url = `/api/outlets/${outletId}/billing-link`;
  const s = useLoad<BillingLink>(url, 60_000);
  const [form, setForm] = useState<{ key: string; branch: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const d = s.data;
  if (!d) return s.error ? <CbmsCard outletId={outletId} toast={toast} /> : null;
  if (!d.available) return <CbmsCard outletId={outletId} toast={toast} />;
  const save = async (on: boolean) => {
    setBusy(true);
    try {
      s.setData(await call<BillingLink>(url, { method: "PUT", body: JSON.stringify({ on, key: form?.key.trim() || null, branch: form?.branch.trim() || null }) }));
      setForm(null);
      toast.show(on ? "Connected to the billing server" : "New tax invoices are made here again");
    } catch (e) { toast.fail(e); } finally { setBusy(false); }
  };
  return (
    <>
      <section className="o-card" style={{ marginTop: 16 }}>
        <div className="o-card-head"><div><h2>Billing server in Nepal</h2><p>Makes, numbers and keeps this outlet&apos;s tax invoices on a server in Nepal. Orders, stock and everything else stay here.</p></div>
          {d.on && <Pill tone={d.problem || d.notAccepted ? "bad" : "ok"}>{d.problem ? "Can't reach it" : d.notAccepted ? `${d.notAccepted} not accepted` : "Connected"}</Pill>}</div>
        <Toggle on={d.on || !!form} label="Make tax invoices on the billing server" help="Invoices made before you switch it on stay here."
          onChange={on => { if (busy) return; if (on) setForm({ key: "", branch: d.branch ?? "" }); else if (d.on) void save(false); else setForm(null); }} />
        {(form || d.on) && (
          <div className="o-form" style={{ marginTop: 12 }}>
            {d.on && d.problem && <p className="err" style={{ margin: 0 }}>{d.problem}</p>}
            {d.on && !d.problem && <p className="sub" style={{ margin: 0 }}>{d.company}, PAN {d.pan}, branch {d.branch}. {d.waiting ? `${d.waiting} waiting to go to the tax department.` : "Nothing is waiting to go to the tax department."}</p>}
            {d.on && d.creditNotesWaiting > 0 && <p className="sub" style={{ margin: 0 }}>{d.creditNotesWaiting} refund{d.creditNotesWaiting > 1 ? "s" : ""} still need{d.creditNotesWaiting > 1 ? "" : "s"} a credit note. They are made by themselves once the billing server answers.</p>}
            {form ? <>
              <div className="row"><label>Key from the billing server<input type="password" autoComplete="off" value={form.key} onChange={e => setForm({ ...form, key: e.target.value })} placeholder={d.branch ? "Leave empty to keep the saved one" : "nb_…"} /></label>
                <label>Branch code<input value={form.branch} autoComplete="off" onChange={e => setForm({ ...form, branch: e.target.value })} placeholder="Leave empty if there is only one" /></label></div>
              <p className="sub" style={{ margin: 0 }}>Make the key there under Settings. The PAN there must be the same as this outlet&apos;s.</p>
              <div className="o-head-actions"><button type="button" className="o-btn primary" disabled={busy || (!d.branch && !form.key.trim())} onClick={() => save(true)}>Check and connect</button>
                <button type="button" className="o-btn" onClick={() => setForm(null)}>Cancel</button></div>
            </> : <div className="o-head-actions"><a className="o-btn small" href={d.url ?? "#"} target="_blank" rel="noreferrer"><Icon name="ExternalLink" size={15} />Open the billing server</a>
              <button type="button" className="o-btn small" onClick={() => setForm({ key: "", branch: d.branch ?? "" })}>Change the key</button></div>}
          </div>
        )}
        <p className="sub" style={{ fontSize: 12.5 }}>The billing program isn&apos;t on the tax department&apos;s approved list yet. If the law makes you use listed billing software, keep using it until this is approved.</p>
      </section>
      {!d.on && <CbmsCard outletId={outletId} toast={toast} />}
    </>
  );
}

function CbmsCard({ outletId, toast }: { outletId: number; toast: ReturnType<typeof useToast> }) {
  const url = `/api/outlets/${outletId}/cbms`;
  const s = useLoad<Cbms>(url, 60_000);
  const [form, setForm] = useState<{ user: string; password: string } | null>(null);
  const d = s.data;
  if (!d || !d.available) return null;
  const save = (on: boolean) => call<Cbms>(url, { method: "PUT", body: JSON.stringify({ on, user: form?.user ?? d.user, password: form?.password || null }) })
    .then(r => { s.setData(r); setForm(null); toast.show(on ? "Bills will be sent" : "Sending is off"); }).catch(toast.fail);
  return (
    <section className="o-card" style={{ marginTop: 16 }}>
      <div className="o-card-head"><div><h2>Send bills to the tax department (CBMS)</h2><p>Only for restaurants the Inland Revenue Department has told to connect. Ask your accountant first.</p></div>
        {d.on && <Pill tone={d.failing ? "bad" : "ok"}>{d.failing ? `${d.failing} not accepted` : "On"}</Pill>}</div>
      <Toggle on={d.on || !!form} label="Send each tax invoice as it's made" help="Uses the user name and password the department gave you. Bills made before you switch it on aren't sent."
        onChange={on => on ? setForm({ user: d.user ?? "", password: "" }) : d.on ? save(false) : setForm(null)} />
      {(form || d.on) && (
        <div className="o-form" style={{ marginTop: 12 }}>
          {d.on && <p className="sub" style={{ margin: 0 }}>{d.sent} sent{d.lastSentAt ? `, last ${when(d.lastSentAt)}` : ""}. {d.waiting} waiting.{d.lastError && <> Last answer: <b>{d.lastError}</b></>}</p>}
          {form ? <>
            <div className="row"><label>CBMS user name<input value={form.user} autoComplete="off" onChange={e => setForm({ ...form, user: e.target.value })} /></label>
              <label>CBMS password<input type="password" autoComplete="new-password" value={form.password} onChange={e => setForm({ ...form, password: e.target.value })} placeholder={d.user ? "Leave empty to keep the saved one" : ""} /></label></div>
            <div className="o-head-actions"><button type="button" className="o-btn primary" disabled={!form.user.trim() || (!d.user && !form.password)} onClick={() => save(true)}>Save and send bills</button>
              <button type="button" className="o-btn" onClick={() => setForm(null)}>Cancel</button></div>
          </> : <div><button type="button" className="o-btn small" onClick={() => setForm({ user: d.user ?? "", password: "" })}>Change the sign-in</button></div>}
        </div>
      )}
      <p className="sub" style={{ fontSize: 12.5 }}>This software isn&apos;t on the department&apos;s approved list yet. If the law makes you use listed billing software, keep using it until this is approved.</p>
    </section>
  );
}
