"use client";
import { useEffect, useState, type FormEvent } from "react";
import { call, SignedOut } from "./api";
import { Icon } from "./icon";
import { PageHead } from "./page-head";

type Status = { on: boolean; model: string | null; usedToday: number; dailyLimit: number };
type Answer = { text: string; check: string[] };
type Use = { day: string; requests: number; failed: number };
export type DraftKind = "ComplaintReply" | "Campaign" | "Notice" | "Dish";
const LANGUAGES = ["English", "Nepali", "Hindi"] as const;
const say = (e: unknown) => e instanceof SignedOut ? "" : e instanceof Error ? e.message : String(e);

let status: Promise<Status> | null = null;
/** Whether the AI assistant is switched on for this restaurant. Null while asking; asked once per page load. */
export function useAssistant(): Status | null {
  const [s, setS] = useState<Status | null>(null);
  useEffect(() => {
    let live = true;
    status ??= call<Status>("/api/assistant").catch(() => { status = null; return { on: false, model: null, usedToday: 0, dailyLimit: 0 }; });
    status.then(x => { if (live) setS(x); });
    return () => { live = false; };
  }, []);
  return s;
}

/** What to look at twice before using an answer. */
export function CheckThis({ items }: { items: string[] }) {
  if (items.length === 0) return null;
  return <p className="ai-check" role="status"><Icon name="TriangleAlert" size={16} /><span><b>Check this:</b> {items.join("; ")}.</span></p>;
}

/** What a complaint reply is drafted from. The customer's phone number stays out. */
export const complaintNotes = (c: { name: string; category: string; details: string; notes: { fromCustomer: boolean; text: string }[] }, say: string) =>
  [`Customer: ${c.name.split(" ")[0]}`, `Complaint (${c.category}): ${c.details}`, ...c.notes.map(n => `${n.fromCustomer ? "Customer wrote" : "Staff note"}: ${n.text}`),
    say.trim() && `Staff want to say: ${say.trim()}`].filter(Boolean).join("\n");

/** "Draft with AI" beside a text box. It fills the box and never sends. Nothing shows when the assistant is off. */
export function DraftButton({ kind, notes, onText }: { kind: DraftKind; notes: string; onText: (text: string) => void }) {
  const ai = useAssistant();
  const [language, setLanguage] = useState<string>("English");
  const [busy, setBusy] = useState(false);
  const [check, setCheck] = useState<string[]>([]);
  const [msg, setMsg] = useState("");
  if (!ai?.on) return null;
  const draft = async () => {
    setBusy(true); setMsg(""); setCheck([]);
    try {
      const a = await call<Answer>("/api/assistant/draft", { method: "POST", body: JSON.stringify({ kind, points: notes.slice(0, 3000), language }) });
      onText(a.text); setCheck(a.check); setMsg("Read it through and change what you like before you send it.");
    } catch (e) { setMsg(say(e)); } finally { setBusy(false); }
  };
  return (
    <div className="ai-draft">
      <button type="button" className="o-btn small" disabled={busy || !notes.trim()} onClick={draft}><Icon name="Sparkles" size={15} />{busy ? "Writing…" : "Draft with AI"}</button>
      <select aria-label="Language of the draft" value={language} onChange={e => setLanguage(e.target.value)}>{LANGUAGES.map(l => <option key={l}>{l}</option>)}</select>
      {msg && <small role="status">{msg}</small>}
      <CheckThis items={check} />
    </div>
  );
}

const ASK_HQ = ["What needs attention at my outlets?", "Which dishes should I push this week?", "How do sales compare with the period before?"];
const ASK_OUTLET = ["What should I do first today?", "Which stock is low?", "How are sales going today?"];
const KINDS: { key: DraftKind; label: string; hint: string }[] = [
  { key: "ComplaintReply", label: "Complaint reply", hint: "What went wrong, and what you did about it" },
  { key: "Campaign", label: "Text offer", hint: "The offer, the dates and the price" },
  { key: "Notice", label: "Notice", hint: "What to do, by when, and why" },
  { key: "Dish", label: "Dish description", hint: "The dish and its main ingredients" },
];

/** The Assistant page: ask about your numbers, or draft a text. The same page serves head office and the outlet site. */
export function AssistantPage({ outlet }: { outlet?: boolean }) {
  const ai = useAssistant();
  const [q, setQ] = useState("");
  const [language, setLanguage] = useState<string>("English");
  const [busy, setBusy] = useState(false);
  const [log, setLog] = useState<{ q: string; a?: Answer; error?: string }[]>([]);
  const [kind, setKind] = useState<DraftKind>("ComplaintReply");
  const [notes, setNotes] = useState("");
  const [text, setText] = useState("");
  const [copied, setCopied] = useState(false);
  const [use, setUse] = useState<Use[] | null>(null);
  useEffect(() => { if (!outlet && ai?.on) call<Use[]>("/api/assistant/usage").then(setUse).catch(() => {}); }, [outlet, ai, log]);

  const ask = async (question: string) => {
    if (!question.trim() || busy) return;
    setBusy(true); setQ("");
    setLog(l => [{ q: question }, ...l]);
    let done: { a?: Answer; error?: string };
    try { done = { a: await call<Answer>("/api/assistant/ask", { method: "POST", body: JSON.stringify({ question, language }) }) }; }
    catch (e) { done = { error: say(e) }; }
    setLog(l => l.map((x, i) => i === 0 ? { ...x, ...done } : x));
    setBusy(false);
  };
  const submit = (e: FormEvent) => { e.preventDefault(); ask(q); };

  return (
    <>
      <PageHead title="Assistant" sub={outlet ? "Ask about your outlet, or get help writing a text." : "Ask about your business, or get help writing a text."}
        help={<>It reads the same reports you can open yourself, and only suggests: it never sends or changes anything. It runs on a free, open AI model on the
          restaurant&apos;s own server, so answers can take a minute, and it can be wrong. Numbers it didn&apos;t find in your reports are pointed out.</>} />
      {ai && !ai.on && <section className="o-card"><h2>The assistant is switched off</h2>
        <p style={{ marginBottom: 0 }}>{ai.dailyLimit === 0 ? "The daily limit is 0. Head office can raise it on the Settings page." : "The server doesn't have an AI model set up yet. Everything else in the app works without it."}</p></section>}
      {ai?.on && <>
        <section className="o-card" aria-labelledby="ask-h">
          <div className="o-card-head"><h2 id="ask-h">Ask about your numbers</h2>
            <select aria-label="Answer in" value={language} onChange={e => setLanguage(e.target.value)}>{LANGUAGES.map(l => <option key={l}>{l}</option>)}</select></div>
          <form className="ai-ask" onSubmit={submit}>
            <input value={q} onChange={e => setQ(e.target.value)} maxLength={500} placeholder="For example: which day is busiest?" aria-label="Your question" />
            <button type="submit" className="o-btn primary" disabled={busy || !q.trim()}>{busy ? "Thinking…" : "Ask"}</button>
          </form>
          <div className="o-choice ai-ideas">{(outlet ? ASK_OUTLET : ASK_HQ).map(x => <button key={x} type="button" disabled={busy} onClick={() => ask(x)}>{x}</button>)}</div>
          <div className="ai-log" aria-live="polite">{log.map((x, i) => (
            <article key={log.length - i}><b>{x.q}</b>
              {x.a ? <><p>{x.a.text}</p><CheckThis items={x.a.check} /></> : x.error !== undefined ? <p className="err">{x.error}</p> : <p className="sub">Reading your reports. This can take a minute…</p>}
            </article>
          ))}</div>
        </section>
        <section className="o-card" aria-labelledby="draft-h">
          <div className="o-card-head"><h2 id="draft-h">Write a text</h2></div>
          <div className="o-form">
            <div className="o-choice">{KINDS.map(k => <button key={k.key} type="button" aria-pressed={kind === k.key} onClick={() => setKind(k.key)}>{k.label}</button>)}</div>
            <label>What it should say<textarea rows={3} maxLength={3000} value={notes} onChange={e => setNotes(e.target.value)} placeholder={KINDS.find(k => k.key === kind)!.hint} /></label>
            <DraftButton kind={kind} notes={notes} onText={t => { setText(t); setCopied(false); }} />
            {text && <><label>Draft<textarea rows={5} value={text} onChange={e => setText(e.target.value)} /></label>
              <div><button type="button" className="o-btn" onClick={() => navigator.clipboard.writeText(text).then(() => setCopied(true)).catch(() => {})}>{copied ? "Copied" : "Copy"}</button></div></>}
          </div>
        </section>
        {!outlet && use && use.length > 0 && <section className="o-card" aria-labelledby="use-h">
          <div className="o-card-head"><h2 id="use-h">Use in the last 30 days</h2><p>Limit {ai.dailyLimit.toLocaleString("en-IN")} a day, set on the Settings page</p></div>
          <div className="scroll"><table><thead><tr><th>Day</th><th className="num">Answers</th><th className="num">Failed</th></tr></thead>
            <tbody>{use.map(u => <tr key={u.day}><td>{new Date(u.day).toLocaleDateString("en-IN", { weekday: "short", day: "numeric", month: "short" })}</td>
              <td className="num">{u.requests}</td><td className="num">{u.failed}</td></tr>)}</tbody></table></div>
        </section>}
      </>}
    </>
  );
}
