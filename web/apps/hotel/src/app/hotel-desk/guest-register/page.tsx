"use client";
import { useState } from "react";
import { call, download } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, PageHead, Pill, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";
import { Choice, country, useSaving, type Guest } from "../front-desk/kit";

type Register = { from: string; to: string; guests: number; foreign: number; fnmisWaiting: number; rows: { stayId: number; room: string | null; checkedInAt: string; checkedOutAt: string | null; guest: Guest }[] };

/** Everyone who stayed, for the authorities when they ask, and the foreign guests still to be entered in FNMIS. */
export default function GuestRegisterPage() {
  const { outletId: id, unlinked, manager } = useOutletScope();
  const [show, setShow] = useState("all");
  const [range, setRange] = useState({ from: "", to: "" });
  const url = `/api/outlets/${id}/hotel`;
  const reg = useLoad<Register>(id ? `${url}/register?${show === "waiting" ? "waiting=true" : `foreign=${show === "foreign"}`}${range.from ? `&from=${range.from}` : ""}${range.to ? `&to=${range.to}` : ""}` : null);
  const toast = useToast();
  const { busy, run } = useSaving(toast);
  if (unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const r = reg.data;
  if (!id || !r) return reg.error ? <p className="err">{reg.error}</p> : <Loading what="Loading the register" />;
  const act = (work: () => Promise<unknown>, done: string) => run(async () => { await work(); toast.show(done); await reg.reload(); });
  const erase = (g: Guest) => { if (window.confirm(`Remove ${g.name}'s details from the register for good? Hotels must keep them for as long as the authorities ask.`)) act(() => call(`${url}/guests/${g.id}/erase`, { method: "POST" }), "Details removed"); };

  return (
    <>
      <PageHead title="Guest register" sub="Every guest with their identity document, as the law asks of hotels."
        help="Foreign guests must also be entered in the immigration department's own website, FNMIS. It has no connection other programs can use, so enter them there and mark them here. Document numbers are shortened; each time somebody looks at a whole number or downloads the register, it goes in the audit log.">
        {manager && <button type="button" className="o-btn" disabled={busy} onClick={() => run(() => download(`${url}/register/export`, `guest-register-${r.from}-to-${r.to}.csv`, { from: r.from, to: r.to, foreignOnly: show !== "all" }))}><Icon name="Download" size={16} />Download</button>}
      </PageHead>
      <section className="o-card">
        <div className="o-card-head">
          <Choice of={[["all", "Everyone"], ["foreign", "From abroad"], ["waiting", "Waiting for FNMIS"]]} value={show} onChange={setShow} />
          {show !== "waiting" && <div className="o-head-actions"><input type="date" className="o-input" value={range.from || r.from} onChange={e => setRange({ ...range, from: e.target.value })} aria-label="From" /><input type="date" className="o-input" value={range.to || r.to} onChange={e => setRange({ ...range, to: e.target.value })} aria-label="To" /></div>}
        </div>
        {r.rows.length === 0 ? <Empty icon="ScrollText" title={show === "waiting" ? "Everyone is in FNMIS" : "No guests on these days"} /> : (
          <div className="o-scroll"><table className="o-table stack">
            <thead><tr><th>Guest</th><th>Room</th><th>In and out</th><th>Document</th><th>FNMIS</th><th /></tr></thead>
            <tbody>{r.rows.map(({ guest: g, ...s }) => (
              <tr key={g.id}><td><b>{g.name}</b><small>{country(g.nationality)}{g.minor ? ", under 18" : ""}{g.phone ? ` · ${g.phone}` : ""}</small></td><td>{s.room ?? "–"}</td>
                <td>{when(s.checkedInAt)}<small>{s.checkedOutAt ? `left ${when(s.checkedOutAt)}` : "staying"}</small></td><td>{g.erased ? "Removed" : <>{g.idType}<small>{g.idNumber}</small></>}</td>
                <td>{g.nationality === "NP" ? "Not needed" : g.erased ? "–" : g.fnmisAt ? <Pill tone="ok">Done</Pill> : <button type="button" className="o-btn small" disabled={busy} onClick={() => act(() => call(`${url}/guests/${g.id}/fnmis`, { method: "PUT", body: JSON.stringify({ done: true }) }), "Marked as done")}>Mark done</button>}</td>
                <td className="num">{manager && s.checkedOutAt && !g.erased && (g.nationality === "NP" || g.fnmisAt) && <button type="button" className="o-btn small danger" disabled={busy} onClick={() => erase(g)}>Remove</button>}</td></tr>))}</tbody>
          </table></div>)}
      </section>
      {toast.node}
    </>
  );
}
