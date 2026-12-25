"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { rupees, shop } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

type Reply = { id: number; fromCustomer: boolean; author: string | null; text: string; at: string };
type Complaint = { code: string; outlet: string; outletPhone: string | null; orderNumber: number | null; name: string; category: string; details: string; status: string;
  createdAt: string; dueAt: string; resolution: string | null; remedy: string | null; remedyAmount: number | null; currency: string; giftCardCode: string | null;
  satisfied: boolean | null; replies: Reply[] };

const when = (s: string) => new Date(s).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
const STATUS: Record<string, string> = {
  Open: "We have it. The outlet will reply by",
  InProgress: "The outlet is working on it.",
  Resolved: "We've put it right. Are you happy with how we sorted it?",
  Closed: "Closed. Thank you for telling us.",
};

/** The customer's private complaint page: replies both ways, the fix, and "are you happy?". */
export default function ComplaintPage() {
  const { t } = useShopT();
  const { code } = useParams<{ code: string }>();
  const [c, setC] = useState<Complaint | null>(null);
  const [text, setText] = useState("");
  const [unhappy, setUnhappy] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { shop<Complaint>(`/complaints/${code}`).then(setC).catch(e => setError(e.message)); }, [code]);

  async function post(path: string, body: object) {
    setBusy(true); setError(null);
    try { setC(await shop<Complaint>(`/complaints/${code}/${path}`, { method: "POST", body })); setText(""); setUnhappy(false); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    setBusy(false);
  }
  if (!c) return error ? <p className="err">{error}</p> : <p className="muted">{t("Loading…")}</p>;
  const given = c.remedy === "WalletCredit" ? t("{amount} added to your Nepali Grains wallet", { amount: rupees(c.remedyAmount ?? 0, c.currency) })
    : c.remedy === "GiftCard" ? t("A {amount} gift card: code {code}", { amount: rupees(c.remedyAmount ?? 0, c.currency), code: c.giftCardCode ?? "" })
    : c.remedy === "Refund" ? t("A refund of {amount}", { amount: rupees(c.remedyAmount ?? 0, c.currency) }) : c.remedy === "Replacement" ? t("A replacement") : null;

  return (
    <>
      <p className="muted">{c.outlet}{c.orderNumber ? ` · ${t("order #{n}", { n: c.orderNumber })}` : ""} · {t(c.category)}</p>
      <h1>{t("Your complaint")}</h1>
      <div className="card">
        <p><b>{t(STATUS[c.status] ?? c.status)}</b>{c.status === "Open" ? ` ${when(c.dueAt)}.` : ""}</p>
        {c.resolution && <p>{c.resolution}</p>}
        {given && <p><b>{given}.</b></p>}
        {c.status === "Resolved" && !unhappy && <div className="chips">
          <button className="chip" disabled={busy} onClick={() => post("feedback", { satisfied: true })}>{t("👍 Yes, thank you")}</button>
          <button className="chip" disabled={busy} onClick={() => setUnhappy(true)}>{t("👎 Not really")}</button>
        </div>}
        {unhappy && <>
          <label className="field">{t("What would make it right?")}<textarea rows={3} value={text} onChange={e => setText(e.target.value)} /></label>
          <button className="primary" disabled={busy} onClick={() => post("feedback", { satisfied: false, text })}>{t("Send")}</button>
        </>}
        {c.outletPhone && <p className="muted">Rather talk? Call {c.outlet}: <a href={`tel:${c.outletPhone}`}>{c.outletPhone}</a></p>}
      </div>
      <div className="card">
        <h2>{t("Messages")}</h2>
        <div className="thread">
          <div className="msg mine"><small>{t("You")} · {when(c.createdAt)}</small><p>{c.details}</p></div>
          {c.replies.map(r => <div key={r.id} className={`msg ${r.fromCustomer ? "mine" : ""}`}><small>{r.author} · {when(r.at)}</small><p>{r.text}</p></div>)}
        </div>
        {c.status !== "Closed" && !unhappy && <>
          <label className="field">{t("Add a message")}<textarea rows={2} value={text} onChange={e => setText(e.target.value)} /></label>
          <button disabled={busy || !text.trim()} onClick={() => post("reply", { text })}>{t("Send message")}</button>
        </>}
        {error && <p className="err">{error}</p>}
      </div>
      <p className="muted">{t("Not happy with the answer?")} <Link href="/about">{t("See who else you can contact")}</Link></p>
    </>
  );
}
