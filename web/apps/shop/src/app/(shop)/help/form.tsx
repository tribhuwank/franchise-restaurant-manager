"use client";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { shop, type ShopOutletSummary, type ShopRules } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

const CATEGORIES = ["Food quality", "Wrong or missing item", "Late delivery", "Rider", "Staff", "Food safety", "Hygiene", "Billing", "Other"];

/** Tell us what went wrong: the outlet replies on a private link, within the target times set on the Settings page. */
export default function HelpForm() {
  const { t } = useShopT();
  const router = useRouter();
  const order = useSearchParams().get("order");
  const [outlets, setOutlets] = useState<ShopOutletSummary[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [form, setForm] = useState({ name: "", phone: "", category: "", details: "" });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [rules, setRules] = useState<ShopRules | null>(null);
  useEffect(() => { shop<ShopRules>("/rules").then(setRules).catch(() => setRules(null)); }, []);
  useEffect(() => { shop<ShopOutletSummary[]>("/outlets").then(l => { setOutlets(l); setOutletId(l.length === 1 ? l[0].id : null); }).catch(e => setError(e.message)); }, []);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setForm({ ...form, [k]: e.target.value });

  async function send(e: FormEvent) {
    e.preventDefault();
    if (!form.category) { setError(t("Pick what it is about.")); return; }
    setBusy(true); setError(null);
    try {
      const r = await shop<{ code: string }>("/complaints", { method: "POST", body: { outletId: order ? null : outletId, trackingCode: order, ...form } });
      router.push(`/help/${r.code}`);
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); setBusy(false); }
  }

  return (
    <>
      <h1>{t("Something not right?")}</h1>
      <p className="muted">{rules ? t("We're sorry. Tell us what happened and the outlet will reply on a private link we text you: within {urgent} hours for food safety or hygiene, within {normal} hours for anything else.", { urgent: rules.complaintUrgentHours, normal: rules.complaintNormalHours }) : t("We're sorry. Tell us what happened and the outlet will reply on a private link we text you.")}</p>
      <form onSubmit={send}>
        {order ? <p className="card-lite">{t("About your order")} <b>{order}</b></p> :
          <label className="field">{t("Outlet")}
            <select required value={outletId ?? ""} onChange={e => setOutletId(Number(e.target.value))}>
              <option value="" disabled>{t("Choose an outlet")}</option>
              {outlets.map(o => <option key={o.id} value={o.id}>{o.name}, {o.city}</option>)}
            </select></label>}
        <h2>{t("What is it about?")}</h2>
        <div className="chips">
          {CATEGORIES.map(c => <button type="button" key={c} className={`chip ${form.category === c ? "on" : ""}`} onClick={() => setForm({ ...form, category: c })}>{t(c)}</button>)}
        </div>
        <label className="field">{t("What happened")}<textarea rows={4} required minLength={10} maxLength={2000} value={form.details} onChange={set("details")}
          placeholder={t("What went wrong, and when?")} /></label>
        <div className="two">
          <label className="field">{t("Your name")}<input required value={form.name} onChange={set("name")} autoComplete="name" /></label>
          <label className="field">{t("Mobile number")}<input required inputMode="tel" value={form.phone} onChange={set("phone")} autoComplete="tel" /></label>
        </div>
        {error && <p className="err">{error}</p>}
        <button className="primary" disabled={busy}>{busy ? t("Sending…") : t("Send")}</button>
      </form>
    </>
  );
}
