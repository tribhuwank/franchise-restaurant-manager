"use client";
import { useEffect, useState } from "react";
import QRCode from "qrcode";
import { call, Refused } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Pill, Toggle, type useToast } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Invoice = { number: string; status: string; title: string; text: string; qr: string | null; printCount: number; buyerName: string | null; cancelReason: string | null };

/** A bill's tax invoice: make it, print it (reprints say so on the paper) or cancel it with a reason. */
export function InvoicePart({ outletId, orderId, toast }: { outletId: number; orderId: number; toast: ReturnType<typeof useToast> }) {
  const url = `/api/outlets/${outletId}/orders/${orderId}/invoice`;
  const [inv, setInv] = useState<Invoice | null | undefined>(undefined);
  const [mode, setMode] = useState<"make" | "cancel" | null>(null);
  const { outlet, manager } = useOutletScope();
  const india = outlet?.countryCode === "IN";
  const [buyer, setBuyer] = useState({ buyerName: "", buyerAddress: "", buyerTaxId: "", buyerState: "" });
  const [full, setFull] = useState(false);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    call<Invoice>(url).then(setInv).catch(e => setInv(e instanceof Refused && e.status === 404 ? null : undefined));
  }, [url]);
  if (inv === undefined) return null;

  const run = async (work: () => Promise<void>) => { setBusy(true); try { await work(); setMode(null); } catch (e) { toast.fail(e); } finally { setBusy(false); } };
  /** Making an invoice prints the original; every print after that is marked as a copy. */
  const paper = (get: () => Promise<Invoice>) => run(async () => {
    const w = window.open("", "_blank", "width=420,height=720"); // opened first, or the browser blocks it as a pop-up
    try {
      const p = await get();
      setInv(p);
      if (!w) throw new Error("The browser blocked the print window. Allow pop-ups for this site, then print a copy.");
      const picture = p.qr ? await QRCode.toDataURL(p.qr, { margin: 1, width: 200 }) : null;
      w.document.write(`<title>${p.number.replace(/[<&]/g, "")}</title><pre style="font:13px/1.35 monospace;margin:16px">${p.text.replace(/[<&]/g, c => c === "<" ? "&lt;" : "&amp;")}</pre>${picture ? `<img src="${picture}" alt="" style="display:block;margin:0 0 16px 80px">` : ""}`);
      w.document.close();
      const img = w.document.querySelector("img");
      if (img) await img.decode().catch(() => {});
      w.focus(); w.print();
    } catch (e) { w?.close(); throw e; }
  });
  const make = () => paper(() => call<Invoice>(url, { method: "POST", body: JSON.stringify({ ...Object.fromEntries(Object.entries(buyer).map(([k, v]) => [k, v.trim() || null])), full }) }));
  const print = () => paper(() => call<Invoice>(`${url}/print`, { method: "POST" }));
  const cancel = () => run(async () => { setInv(await call<Invoice>(`${url}/cancel`, { method: "POST", body: JSON.stringify({ reason }) })); toast.show("Invoice cancelled"); });
  const live = inv && inv.status !== "Cancelled";

  return (
    <div className="o-form">
      <h3 style={{ margin: 0 }}>Tax invoice</h3>
      {inv && <p className="sub" style={{ margin: 0 }}><b>{inv.number}</b>{inv.buyerName ? ` for ${inv.buyerName}` : ""} {live ? <Pill tone="ok">Printed {inv.printCount}×</Pill> : <Pill tone="bad">Cancelled: {inv.cancelReason}</Pill>}</p>}
      {mode === "make" && <>
        <label>Buyer&apos;s name (optional)<input value={buyer.buyerName} maxLength={120} onChange={e => setBuyer({ ...buyer, buyerName: e.target.value })} /></label>
        <label>Buyer&apos;s address<input value={buyer.buyerAddress} maxLength={200} onChange={e => setBuyer({ ...buyer, buyerAddress: e.target.value })} /></label>
        <label>Buyer&apos;s {india ? "GSTIN" : "PAN"}<input value={buyer.buyerTaxId} maxLength={15} onChange={e => setBuyer({ ...buyer, buyerTaxId: e.target.value })} /></label>
        {india ? <label>Buyer&apos;s state<input value={buyer.buyerState} maxLength={40} onChange={e => setBuyer({ ...buyer, buyerState: e.target.value })} /></label>
          : <Toggle on={full} onChange={setFull} label="Full tax invoice" help="Switch on if the customer asks. Bills over Rs 10,000 and buyers with a PAN always get one." />}
        <span className="hint">An invoice can&apos;t be changed once it&apos;s made, only cancelled.</span>
      </>}
      {mode === "cancel" && <label>Why is it cancelled?<input value={reason} maxLength={200} onChange={e => setReason(e.target.value)} placeholder="Wrong buyer name" /></label>}
      <div className="o-head-actions">
        {mode === "make" ? <button type="button" className="o-btn primary" disabled={busy} onClick={make}>Make and print</button>
          : mode === "cancel" ? <button type="button" className="o-btn danger" disabled={busy || !reason.trim()} onClick={cancel}>Cancel the invoice</button>
          : <>
            {!live && <button type="button" className="o-btn" onClick={() => setMode("make")}><Icon name="FileText" size={16} />Make a tax invoice</button>}
            {inv && <button type="button" className="o-btn" disabled={busy} onClick={print}><Icon name="Printer" size={16} />Print a copy</button>}
            {live && manager && <button type="button" className="o-btn small danger" onClick={() => setMode("cancel")}>Cancel it</button>}
          </>}
        {mode && <button type="button" className="o-btn" onClick={() => setMode(null)}>Back</button>}
      </div>
    </div>
  );
}
