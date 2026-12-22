"use client";
import Link from "next/link";
import { useState, type FormEvent } from "react";
import { shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** Public form for people who want to open a Nepali Grains outlet. It lands in head office's Franchise sales page. */
export default function FranchiseEnquiryPage() {
  const { t } = useShopT();
  const [form, setForm] = useState({ name: "", phone: "", email: "", countryCode: "NP", city: "", area: "", investment: "", experience: "", message: "" });
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value });

  async function send(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError(null);
    try {
      await shop("/franchise-enquiry", { method: "POST", body: Object.fromEntries(Object.entries(form).map(([k, v]) => [k, v.trim() === "" && k !== "name" ? null : v])) });
      setSent(true);
    } catch (err) { setError(err instanceof Error ? err.message : String(err)); }
    setBusy(false);
  }

  if (sent) return (
    <>
      <h1>{t("Thank you, {name}", { name: form.name.split(" ")[0] })}</h1>
      <p>{t("Our franchise team has your details and will call you on {phone} within a few working days.", { phone: form.phone })}</p>
      <Link href="/order" className="chip">{t("Back to the menu")}</Link>
    </>
  );

  return (
    <>
      <h1>{t("Open a Nepali Grains")}</h1>
      <p className="muted">{t("We are growing across Nepal and India. Tell us a little about yourself and where you'd like to open, and our franchise team will get in touch.")}</p>
      <div className="steps">
        {["Enquiry", "Meeting and site visit", "Application", "Agreement", "Fit-out and training", "Opening day"].map((s, i) => <div key={s}><b>{i + 1}</b><span>{s}</span></div>)}
      </div>
      <form onSubmit={send}>
        <h2>{t("About you")}</h2>
        <label className="field">{t("Your name")}<input required value={form.name} onChange={set("name")} autoComplete="name" /></label>
        <label className="field">{t("Mobile number")}<input required inputMode="tel" value={form.phone} onChange={set("phone")} autoComplete="tel" /></label>
        <label className="field">{t("Email (optional)")}<input type="email" value={form.email} onChange={set("email")} autoComplete="email" /></label>
        <h2>{t("Where")}</h2>
        <div className="chips">
          {[["NP", "Nepal"], ["IN", "India"]].map(([c, n]) => <button key={c} type="button" className={`chip ${form.countryCode === c ? "on" : ""}`} onClick={() => setForm({ ...form, countryCode: c })}>{n}</button>)}
        </div>
        <label className="field">{t("City")}<input required value={form.city} onChange={set("city")} /></label>
        <label className="field">{t("Area or site you have in mind (optional)")}<input value={form.area} onChange={set("area")} /></label>
        <h2>{t("A bit more (optional)")}</h2>
        <label className="field">{t("How much could you invest?")}<input value={form.investment} onChange={set("investment")} placeholder={form.countryCode === "NP" ? "e.g. Rs 60-80 lakh" : "e.g. ₹40-50 lakh"} /></label>
        <label className="field">{t("Food or business experience")}<input value={form.experience} onChange={set("experience")} /></label>
        <label className="field">{t("Anything else")}<textarea rows={3} maxLength={1000} value={form.message} onChange={set("message")} /></label>
        {error && <p className="err" role="alert">{error}</p>}
        <button className="go" style={{ width: "100%" }} disabled={busy}><span>{busy ? t("Sending…") : t("Send enquiry")}</span><span>→</span></button>
        <p className="muted" style={{ fontSize: 13 }}>{t("We only use these details to talk to you about a franchise.")}</p>
      </form>
    </>
  );
}
