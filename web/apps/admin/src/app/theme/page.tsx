"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useEffect, useMemo, useState, type CSSProperties } from "react";
import { API_URL, call, SignedOut, upload } from "@ng/ui/api";
import { applyTheme, checks, cssVars, emblem, grade, isHex, PRESETS, type BrandTheme, type ThemeMode } from "@ng/ui/brand";
import { PageHead } from "@ng/ui/page-head";

type Saved = BrandTheme & { updatedAt: string | null; updatedBy: string | null };
const MODES: { v: ThemeMode; label: string }[] = [{ v: "system", label: "Follow the device" }, { v: "light", label: "Always light" }, { v: "dark", label: "Always dark" }];
const abs = (u: string | null) => (u && u.startsWith("/") ? API_URL + u : u);

/** Head office picks the brand colours, logo and light/dark look once; every web app, the outlet site, the customer site and the staff phone app follow. */
export default function ThemePage() {
  const [saved, setSaved] = useState<Saved | null>(null);
  const [primary, setPrimary] = useState("#f2621c");
  const [accent, setAccent] = useState("#22a05e");
  const [mode, setMode] = useState<ThemeMode>("system");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg({ ok: false, text: e instanceof Error ? e.message : String(e) }); };

  const take = (t: Saved) => { setSaved(t); setPrimary(t.primary); setAccent(t.accent); setMode(t.mode); };
  useEffect(() => { call<Saved>("/api/theme").then(take).catch(fail); }, []);

  const valid = isHex(primary) && isHex(accent);
  const results = useMemo(() => (valid ? checks({ primary, accent }) : []), [valid, primary, accent]);
  const blocked = results.length > 0 && results[0].ratio < 3;
  const dirty = !!saved && (saved.primary !== primary.toLowerCase() || saved.accent !== accent.toLowerCase() || saved.mode !== mode);
  const preview = valid ? (cssVars({ primary, accent, mode }) as CSSProperties) : undefined;

  function after(t: Saved, text: string) {
    take(t);
    applyTheme({ ...t, logoUrl: abs(t.logoUrl) });
    setMsg({ ok: true, text });
  }

  async function save() {
    setMsg(null); setBusy(true);
    try { after(await call<Saved>("/api/theme", { method: "PUT", body: JSON.stringify({ primary, accent, mode }) }), "Saved. Every app picks up the new look the next time a page opens."); }
    catch (e) { fail(e); } finally { setBusy(false); }
  }

  async function sendLogo(f: File | undefined) {
    if (!f) return;
    setMsg(null); setBusy(true);
    try { after(await upload<Saved>("/api/theme/logo", f, f.name), "Logo saved."); }
    catch (e) { fail(e); } finally { setBusy(false); }
  }

  async function dropLogo() {
    setMsg(null); setBusy(true);
    try { after(await call<Saved>("/api/theme/logo", { method: "DELETE" }), "Back to the NG emblem."); }
    catch (e) { fail(e); } finally { setBusy(false); }
  }

  return (
    <>
      <PageHead title="Theme & logo" sub="The colours and logo every site and app uses."
        help={<>Our own look, in one place. Pick the main colour and a second colour; every head office page, the outlet site, the customer website and the staff phone app use them. Shades, tints and dark-mode versions are worked out for you.</>} />
      {msg && <p className={msg.ok ? "notice" : "err"} role="status">{msg.text}</p>}

      <div className="theme-grid">
        <section className="card-lite theme-form">
          <h2>Ready-made</h2>
          <div className="theme-presets">
            {PRESETS.map(p => {
              const on = p.primary === primary.toLowerCase() && p.accent === accent.toLowerCase();
              return (
                <button key={p.name} type="button" className={on ? "on" : undefined} aria-pressed={on} onClick={() => { setPrimary(p.primary); setAccent(p.accent); }}>
                  <span className="sw" style={{ background: p.primary }} /><span className="sw" style={{ background: p.accent }} />{p.name}
                </button>
              );
            })}
          </div>

          <h2>Colours</h2>
          {([["Main colour", "Buttons, links, active menu items, charts", primary, setPrimary], ["Second colour", "Good news, success ticks, the grains in the logo", accent, setAccent]] as const).map(([label, help, v, set]) => (
            <label key={label} className="theme-colour">
              <span><b>{label}</b><small>{help}</small></span>
              <input type="color" value={isHex(v) ? v : "#000000"} onChange={e => set(e.target.value)} aria-label={`${label} picker`} />
              <input value={v} onChange={e => set(e.target.value.trim())} maxLength={7} spellCheck={false} aria-label={`${label} hex code`} aria-invalid={!isHex(v)} />
            </label>
          ))}

          <h2>Light or dark</h2>
          <div className="seg" role="group" aria-label="Light or dark">
            {MODES.map(m => <button key={m.v} type="button" aria-pressed={mode === m.v} onClick={() => setMode(m.v)}>{m.label}</button>)}
          </div>

          <h2>Can everyone read it?</h2>
          <table>
            <thead><tr><th>Check</th><th className="num">Contrast</th><th>Result</th></tr></thead>
            <tbody>
              {results.map(r => (
                <tr key={r.what}>
                  <td>{r.what}</td>
                  <td className="num">{r.ratio.toFixed(1)} : 1</td>
                  <td><span className={`pill ${r.ratio >= r.need ? "up" : "down"}`}>{r.ratio >= r.need ? grade(r.ratio) : `Too faint (needs ${r.need})`}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
          {blocked && <p className="err">White text is hard to read on this main colour. Pick a darker shade before saving.</p>}
          {!valid && <p className="err">Colours are 6-digit hex codes, like #f2621c.</p>}

          <div className="theme-actions">
            <button type="button" className="primary" disabled={!valid || blocked || !dirty || busy} onClick={save}>Save theme</button>
            {dirty && saved && <button type="button" onClick={() => take(saved)}>Undo changes</button>}
          </div>
          {saved?.updatedAt && <p className="sub">Last changed {new Date(saved.updatedAt).toLocaleString()}{saved.updatedBy ? ` by ${saved.updatedBy}` : ""}.</p>}
        </section>

        <section className="theme-side">
          <div className="card-lite">
            <h2>Logo</h2>
            <div className="theme-logo">
              {/* eslint-disable-next-line @next/next/no-img-element */}
              <img src={abs(saved?.logoUrl ?? null) ?? emblem(saved)} alt="Current logo" />
              <div>
                <p className="sub">A square PNG, JPEG or WebP, up to 1 MB. 512 × 512 looks sharp everywhere.</p>
                <label className="primary">Upload logo<input type="file" accept="image/png,image/jpeg,image/webp" hidden disabled={busy} onChange={e => sendLogo(e.target.files?.[0])} /></label>
                {saved?.logoUrl && <button type="button" className="linkish" onClick={dropLogo} disabled={busy}>Use the NG emblem again</button>}
              </div>
            </div>
          </div>

          <div className="card-lite theme-preview" style={preview} aria-label="Preview">
            <h2>Preview</h2>
            <div className="tp-bar"><b><BrandName /></b><span className="tp-pill on">Dashboard</span><span className="tp-pill">Sell</span></div>
            <p>Today&apos;s sales are <b className="up">up 12%</b>. <a href="#" onClick={e => e.preventDefault()}>See the details</a></p>
            <div className="tp-row">
              <button type="button" className="primary">Take order</button>
              <span className="pill">Preparing</span>
              <span className="tp-ok">✓ Paid</span>
            </div>
            <div className="track"><div className="fill" style={{ width: "68%" }} /></div>
            <div className="tp-tiles"><i style={{ background: "var(--t-orange)" }} /><i style={{ background: "var(--t-mint)" }} /><i style={{ background: "var(--tint)" }} /><i style={{ background: "var(--p-mint)" }} /></div>
          </div>
        </section>
      </div>
    </>
  );
}
