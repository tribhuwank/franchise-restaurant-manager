"use client";

import Link from "@ng/ui/link";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Discount = {
  id: number; name: string; kind: "Percent" | "Amount"; value: number; countryCode: string | null; minSpend: number; maxAmount: number;
  managerOnly: boolean; active: boolean; validFrom: string | null; validTo: string | null;
};
type Member = { id: number; countryCode: string; phone: string; name: string | null; points: number; visits: number; lastVisitAt: string | null };

const blank = { name: "", kind: "Percent" as Discount["kind"], value: "", countryCode: "", minSpend: "", maxAmount: "", managerOnly: false, validFrom: "", validTo: "" };
const cur = (cc: string | null) => (cc === "NP" ? "Rs" : cc === "IN" ? "₹" : "");
const describe = (d: Discount) => {
  const parts = [d.kind === "Percent" ? `${d.value}% off` : `${cur(d.countryCode)} ${d.value} off`];
  if (d.minSpend > 0) parts.push(`bill over ${cur(d.countryCode)} ${d.minSpend}`);
  if (d.maxAmount > 0) parts.push(`at most ${cur(d.countryCode)} ${d.maxAmount}`);
  return parts.join(", ");
};

/** Offers the tills can give, and the loyalty members with the most points. */
export default function OffersPage() {
  const [offers, setOffers] = useState<Discount[]>([]);
  const [members, setMembers] = useState<Member[]>([]);
  const [form, setForm] = useState(blank);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => {
    call<Discount[]>("/api/discounts").then(setOffers).catch(fail);
    call<Member[]>("/api/customers").then(setMembers).catch(fail);
  }, []);
  useEffect(load, [load]);

  async function add(e: FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await call("/api/discounts", { method: "POST", body: JSON.stringify({
        name: form.name, kind: form.kind, value: Number(form.value), countryCode: form.countryCode || null,
        minSpend: Number(form.minSpend || 0), maxAmount: Number(form.maxAmount || 0), managerOnly: form.managerOnly,
        validFrom: form.validFrom || null, validTo: form.validTo || null,
      }) });
      setForm(blank);
      setMsg(`Offer "${form.name}" added. Tills see it the next time they open.`);
      load();
    } catch (err) { fail(err); }
  }

  async function toggle(d: Discount) {
    try {
      await call(`/api/discounts/${d.id}`, { method: "PUT", body: JSON.stringify({ ...d, active: !d.active }) });
      load();
    } catch (err) { fail(err); }
  }

  const set = (k: keyof typeof blank) => (e: { target: { value: string } }) => setForm(f => ({ ...f, [k]: e.target.value }));
  return (
    <>
      <PageHead title="Offers and loyalty" sub="Discounts, and how members earn and spend points."
        help={<>Offers come off the menu price before tax. Members earn and spend points by the rules on the <Link href="/settings">Settings</Link> page (to start: 1 point for every 100 rupees paid, at least 100 points at a time, each worth 1 rupee off).</>} />
      {msg && <p>{msg}</p>}
      <div className="scroll">
        <table>
          <thead><tr><th>Offer</th><th>What it gives</th><th>Country</th><th>Dates</th><th>Who</th><th>Status</th><th></th></tr></thead>
          <tbody>
            {offers.map(d => (
              <tr key={d.id}>
                <td>{d.name}</td><td>{describe(d)}</td><td>{d.countryCode ?? "All"}</td>
                <td>{d.validFrom || d.validTo ? `${d.validFrom ?? "…"} to ${d.validTo ?? "…"}` : "Always"}</td>
                <td>{d.managerOnly ? "Managers" : "Any till"}</td>
                <td>{d.active ? "On" : "Off"}</td>
                <td><button onClick={() => toggle(d)}>{d.active ? "Turn off" : "Turn on"}</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <h2>New offer</h2>
      <form className="filters" onSubmit={add}>
        <label>Name<input required maxLength={60} value={form.name} onChange={set("name")} style={{ width: 200 }} /></label>
        <label>Type<select value={form.kind} onChange={set("kind")}><option value="Percent">Percent off</option><option value="Amount">Amount off</option></select></label>
        <label>{form.kind === "Percent" ? "Percent" : "Amount"}<input required type="number" min={1} max={form.kind === "Percent" ? 100 : undefined} value={form.value} onChange={set("value")} /></label>
        <label>Country<select value={form.countryCode} onChange={set("countryCode")} required={form.kind === "Amount"}>
          <option value="">{form.kind === "Amount" ? "Choose" : "All"}</option><option value="NP">Nepal</option><option value="IN">India</option></select></label>
        <label>Minimum bill<input type="number" min={0} value={form.minSpend} onChange={set("minSpend")} /></label>
        {form.kind === "Percent" && <label>Most off<input type="number" min={0} value={form.maxAmount} onChange={set("maxAmount")} placeholder="No limit" /></label>}
        <label>From<input type="date" value={form.validFrom} onChange={set("validFrom")} style={{ width: 150 }} /></label>
        <label>To<input type="date" value={form.validTo} onChange={set("validTo")} style={{ width: 150 }} /></label>
        <label style={{ display: "flex", alignItems: "center", gap: 6 }}>
          <input type="checkbox" checked={form.managerOnly} onChange={e => setForm(f => ({ ...f, managerOnly: e.target.checked }))} style={{ width: 20, minHeight: 20 }} />Managers only</label>
        <button className="pri" type="submit">Add offer</button>
      </form>

      <h2>Top members</h2>
      {members.length === 0 ? <p className="sub">No members yet. Tills add one by entering a mobile number with an order.</p> : (
        <div className="scroll">
          <table>
            <thead><tr><th>Name</th><th>Mobile</th><th>Country</th><th className="num">Points</th><th className="num">Visits</th><th>Last visit</th></tr></thead>
            <tbody>
              {members.slice(0, 50).map(m => (
                <tr key={m.id}>
                  <td>{m.name ?? "—"}</td><td>{m.phone}</td><td>{m.countryCode}</td>
                  <td className="num">{m.points}</td><td className="num">{m.visits}</td>
                  <td>{m.lastVisitAt ? new Date(m.lastVisitAt).toLocaleDateString() : ""}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}
