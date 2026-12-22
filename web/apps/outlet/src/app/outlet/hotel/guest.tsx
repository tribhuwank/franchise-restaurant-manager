"use client";
import { useState } from "react";
import { call } from "@ng/ui/api";
import { COUNTRIES, Choice, ID_TYPES, useSaving, type Guest, type T } from "./kit";

/** One person for the guest register, from the document they show. */
export function GuestForm({ url, stayId, guest, today, first, onDone, onCancel, toast }: { url: string; stayId: number; guest?: Guest; today: string; first?: { name: string; phone: string | null }; onDone: () => void; onCancel?: () => void; toast: T }) {
  const [f, setF] = useState({
    name: guest?.name ?? first?.name ?? "", nationality: guest?.nationality ?? "NP", idType: guest?.idType ?? "Citizenship", idNumber: "", phone: guest?.phone ?? first?.phone ?? "", address: guest?.address ?? "",
    temporaryAddress: guest?.temporaryAddress ?? "", gender: guest?.gender ?? "", birthDate: guest?.birthDate ?? "", minor: guest?.minor ?? false, visaNumber: "", visaExpires: guest?.visaExpires ?? "", comingFrom: guest?.comingFrom ?? "",
    goingTo: guest?.goingTo ?? "", purpose: guest?.purpose ?? "", guardianName: guest?.guardianName ?? "", guardianRelation: guest?.guardianRelation ?? "", guardianPhone: guest?.guardianPhone ?? "", guardianAgreed: guest?.guardianAgreed ?? false,
  });
  const { busy, run } = useSaving(toast);
  const set = (x: Partial<typeof f>) => setF(v => ({ ...v, ...x }));
  const foreign = f.nationality !== "NP";
  const passport = foreign && f.nationality !== "IN";
  const eighteen = `${Number(today.slice(0, 4)) - 18}${today.slice(4)}`;
  const minor = f.birthDate ? f.birthDate > eighteen : f.minor;
  const nation = (nationality: string) => set({ nationality, idType: nationality === "NP" ? "Citizenship" : nationality === "IN" ? "Aadhaar" : "Passport" });
  const save = () => run(async () => {
    const body = Object.fromEntries(Object.entries({ ...f, minor }).map(([k, v]) => [k, typeof v === "string" ? v.trim() || null : v]));
    await call(guest ? `${url}/guests/${guest.id}` : `${url}/stays/${stayId}/guests`, { method: guest ? "PUT" : "POST", body: JSON.stringify(body) });
    toast.show(guest ? "Guest changed" : `${f.name.trim()} is on the register`);
    onDone();
  });

  return (
    <div className="o-form">
      <div className="row">
        <label>Name, as on the document<input value={f.name} maxLength={80} onChange={e => set({ name: e.target.value })} /></label>
        <label>Nationality<select value={f.nationality} onChange={e => nation(e.target.value)}>{COUNTRIES.map(c => <option key={c.code} value={c.code}>{c.name}</option>)}</select></label>
      </div>
      <div className="row">
        <label>Document<select value={f.idType} disabled={passport} onChange={e => set({ idType: e.target.value })}>{ID_TYPES.filter(t => !(foreign && t === "Citizenship")).map(t => <option key={t}>{t}</option>)}</select></label>
        <label>Number on it<input value={f.idNumber} maxLength={40} autoComplete="off" onChange={e => set({ idNumber: e.target.value })} placeholder={guest ? `${guest.idNumber} (leave empty to keep)` : ""} /></label>
        <label>Date of birth<input type="date" value={f.birthDate} max={today} onChange={e => set({ birthDate: e.target.value })} /></label>
      </div>
      {!f.birthDate && <div className="o-field">Age<Choice of={[["adult", "18 or older"], ["minor", "Under 18"]]} value={f.minor ? "minor" : "adult"} onChange={v => set({ minor: v === "minor" })} /></div>}
      <div className="row">
        <label>Phone{minor ? " (optional)" : ""}<input inputMode="tel" value={f.phone} maxLength={20} onChange={e => set({ phone: e.target.value })} /></label>
        <label>Permanent address<input value={f.address} maxLength={200} onChange={e => set({ address: e.target.value })} placeholder={foreign ? "City, country" : "Municipality-ward, district"} /></label>
        <label>Temporary address (if different)<input value={f.temporaryAddress} maxLength={200} onChange={e => set({ temporaryAddress: e.target.value })} /></label>
      </div>
      {passport && <div className="row">
        <label>Visa number<input value={f.visaNumber} maxLength={40} autoComplete="off" onChange={e => set({ visaNumber: e.target.value })} placeholder={guest?.visaNumber ? `${guest.visaNumber} (leave empty to keep)` : ""} /></label>
        <label>Visa ends<input type="date" value={f.visaExpires} onChange={e => set({ visaExpires: e.target.value })} /></label>
      </div>}
      {minor && <>
        <span className="hint">A guest under 18 needs a parent or guardian on record. If no adult stays in the room, phone them first and check in only if they agree.</span>
        <div className="row">
          <label>Parent or guardian<input value={f.guardianName} maxLength={80} onChange={e => set({ guardianName: e.target.value })} /></label>
          <label>Relation<input value={f.guardianRelation} maxLength={40} onChange={e => set({ guardianRelation: e.target.value })} placeholder="Mother" /></label>
          <label>Their phone<input inputMode="tel" value={f.guardianPhone} maxLength={20} onChange={e => set({ guardianPhone: e.target.value })} /></label>
        </div>
        <div className="o-field">Did they agree by phone?<Choice of={[["no", "Not asked"], ["yes", "Yes, they agreed"]]} value={f.guardianAgreed ? "yes" : "no"} onChange={v => set({ guardianAgreed: v === "yes" })} /></div>
      </>}
      <details className="o-help"><summary>More details</summary>
        <div className="row" style={{ marginTop: 8 }}>
          <label>Gender<select value={f.gender} onChange={e => set({ gender: e.target.value })}><option value="">Not given</option><option>Female</option><option>Male</option><option>Other</option></select></label>
          <label>Coming from<input value={f.comingFrom} maxLength={80} onChange={e => set({ comingFrom: e.target.value })} /></label>
          <label>Going to<input value={f.goingTo} maxLength={80} onChange={e => set({ goingTo: e.target.value })} /></label>
          <label>Purpose<input value={f.purpose} maxLength={80} onChange={e => set({ purpose: e.target.value })} placeholder="Holiday, work" /></label>
        </div>
      </details>
      <div className="o-head-actions">
        <button type="button" className="o-btn primary" disabled={busy || !f.name.trim() || (!guest && !f.idNumber.trim()) || !f.address.trim() || (!minor && !f.phone.trim())} onClick={save}>{guest ? "Save the guest" : "Add to the register"}</button>
        {onCancel && <button type="button" className="o-btn" onClick={onCancel}>Cancel</button>}
      </div>
    </div>
  );
}
