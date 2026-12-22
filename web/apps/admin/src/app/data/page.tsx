"use client";
import { useState } from "react";
import { call, download, session } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Erased = { orders: number; deliveries: number; bookings: number; other: number; kept: string };

/** Take a copy of everything, and answer a customer who asks what's kept about them or wants it removed. */
export default function DataPage() {
  const [owner] = useState(() => typeof window !== "undefined" && session.get()?.user.role === "Owner");
  const [who, setWho] = useState({ country: "NP", phone: "" });
  const [sure, setSure] = useState(false);
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState<{ text: string; bad?: boolean } | null>(null);
  const run = async (work: () => Promise<string>) => {
    setBusy(true); setMsg(null);
    try { setMsg({ text: await work() }); } catch (e) { setMsg({ text: e instanceof Error ? e.message : String(e), bad: true }); } finally { setBusy(false); setSure(false); }
  };
  const day = new Date().toLocaleDateString("en-CA");
  return (
    <>
      <PageHead title="Your data" sub="It belongs to you: take a copy whenever you like, and answer customers who ask about theirs." />
      {msg && <p className={msg.bad ? "err" : "sub"} role={msg.bad ? "alert" : "status"}>{msg.text}</p>}
      <section className="card" style={{ display: "grid", gap: 10, justifyItems: "start", marginBottom: 16 }}>
        <h2 style={{ margin: 0 }}>Download everything</h2>
        <p className="sub" style={{ margin: 0 }}>A ZIP with every order, bill, customer, dish, payslip and ledger entry, as files other software can read. Passwords, keys and gift card codes are left out.
          It holds customers&apos; names and numbers, so keep it somewhere safe. Each download is written in the audit log.</p>
        {owner ? <button type="button" className="primary" disabled={busy} onClick={() => run(async () => { await download("/api/export", `restaurant-data-${day}.zip`, {}); return "Downloaded."; })}>{busy ? "Working…" : "Download everything"}</button>
          : <p className="sub" style={{ margin: 0 }}>Only the owner can download this.</p>}
      </section>
      <section className="card" style={{ display: "grid", gap: 10 }}>
        <h2 style={{ margin: 0 }}>One customer</h2>
        <p className="sub" style={{ margin: 0 }}>When a customer asks what you keep about them, or wants it removed. Check first that the number is theirs, for example by calling it.</p>
        <div className="filters" style={{ padding: 0 }}>
          <label>Country<select value={who.country} onChange={e => { setWho({ ...who, country: e.target.value }); setSure(false); }}><option value="NP">Nepal</option><option value="IN">India</option></select></label>
          <label>Mobile number<input inputMode="tel" value={who.phone} onChange={e => { setWho({ ...who, phone: e.target.value }); setSure(false); }} placeholder="98XXXXXXXX" /></label>
        </div>
        <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
          <button type="button" disabled={busy || who.phone.trim().length < 7} onClick={() => run(async () => { await download("/api/privacy/customers/export", `customer-${who.phone.trim()}.json`, who); return "Downloaded what's kept about this number."; })}>Download their data</button>
          {!sure ? <button type="button" disabled={busy || who.phone.trim().length < 7} onClick={() => setSure(true)}>Remove their details…</button>
            : <button type="button" className="primary" disabled={busy} onClick={() => run(async () => {
                const r = await call<Erased>("/api/privacy/customers/erase", { method: "POST", body: JSON.stringify(who) });
                return `Removed their details from ${r.orders} orders, ${r.deliveries} deliveries, ${r.bookings} bookings and ${r.other} other records. ${r.kept}`;
              })}>Yes, remove {who.phone.trim()} for good</button>}
        </div>
        <p className="sub" style={{ margin: 0 }}>Their name, number and addresses go; the sales stay without a name. Tax invoices keep the buyer&apos;s name because the law asks for it. This can&apos;t be undone.</p>
      </section>
    </>
  );
}
