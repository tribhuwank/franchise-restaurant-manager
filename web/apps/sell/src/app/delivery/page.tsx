"use client";
import { useCallback, useEffect, useState } from "react";
import { call, money, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Channel = { id: number; code: string; name: string; countryCode: string; commissionRate: number; commissionTaxRate: number; collectsTax: boolean; active: boolean };
type Row = { outletId: number; outlet: string; channel: string; channelName: string; currency: string; orders: number; gross: number; tax: number;
  taxPaidByPlatform: number; commission: number; commissionTax: number; expectedPayout: number; expectedPayoutInr: number };
type Report = { from: string; to: string; rows: Row[]; grossInr: number; commissionInr: number; expectedPayoutInr: number };
type OwnRow = { outletId: number; outlet: string; currency: string; orders: number; delivered: number; failed: number; fees: number; feesInr: number;
  averageMinutes: number | null; onTime: number; cashNotHandedIn: number };
type PayRow = { outletId: number; outlet: string; riderId: number; rider: string; currency: string; deliveries: number; km: number; pay: number; tips: number;
  paid: number; owed: number; totalInr: number };

// The browser's own date, not UTC, so late-evening orders in India and Nepal are included.
const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const amt = (v: number, cur: string) => `${cur === "NPR" ? "Rs" : "₹"} ${Math.round(v).toLocaleString("en-IN")}`;

/** What each delivery app should pay each outlet, to check against the app's payout statement, and each app's terms. */
export default function DeliveryPage() {
  const [from, setFrom] = useState(() => iso(new Date(Date.now() - 6 * 864e5)));
  const [to, setTo] = useState(() => iso(new Date()));
  const [report, setReport] = useState<Report | null>(null);
  const [channels, setChannels] = useState<Channel[]>([]);
  const [own, setOwn] = useState<OwnRow[]>([]);
  const [pay, setPay] = useState<PayRow[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setMsg(e instanceof Error ? e.message : String(e)); };
  const load = useCallback(() => {
    call<Report>(`/api/reports/delivery?from=${from}&to=${to}`).then(r => { setReport(r); setMsg(null); }).catch(fail);
    call<Channel[]>("/api/channels").then(setChannels).catch(fail);
    call<{ rows: OwnRow[] }>(`/api/reports/own-delivery?from=${from}&to=${to}`).then(r => setOwn(r.rows)).catch(fail);
    call<{ rows: PayRow[] }>(`/api/reports/rider-pay?from=${from}&to=${to}`).then(r => setPay(r.rows)).catch(fail);
  }, [from, to]);
  useEffect(load, [load]);

  async function save(c: Channel, change: Partial<Channel>) {
    try {
      const next = { ...c, ...change };
      await call(`/api/channels/${c.id}`, { method: "PUT", body: JSON.stringify({ commissionRate: next.commissionRate, commissionTaxRate: next.commissionTaxRate, collectsTax: next.collectsTax, active: next.active }) });
      setMsg(`${c.name} saved. New orders use it; orders already taken keep their commission.`);
      load();
    } catch (e) { fail(e); }
  }

  return (
    <>
      <PageHead title="Delivery" sub="Delivery apps and your own riders."
        help={<>Expected payout = order totals, less GST the app pays itself (Zomato and Swiggy, under GST section 9(5)), less commission and the tax on it. Check it against each app&apos;s payout statement. Refunds the app gives customers are settled by the app and aren&apos;t taken off here.</>} />
      <div className="filters">
        <label>From<input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
        <label>To<input type="date" value={to} onChange={e => setTo(e.target.value)} /></label>
      </div>
      {msg && <p>{msg}</p>}
      {report && (
        <div className="kpis">
          <div><b>{money(report.grossInr)}</b><span>Delivery app sales</span></div>
          <div><b>{money(report.commissionInr)}</b><span>Commission with tax</span></div>
          <div><b>{money(report.expectedPayoutInr)}</b><span>Expected payout</span></div>
        </div>
      )}
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th>App</th><th className="num">Orders</th><th className="num">Sales</th><th className="num">Tax paid by app</th><th className="num">Commission</th><th className="num">Tax on commission</th><th className="num">Expected payout</th></tr></thead>
          <tbody>
            {report?.rows.length === 0 && <tr><td colSpan={8} className="sub">No delivery app orders in these dates.</td></tr>}
            {report?.rows.map(r => (
              <tr key={`${r.outletId}-${r.channel}`}>
                <td>{r.outlet}</td><td>{r.channelName}</td><td className="num">{r.orders}</td>
                <td className="num">{amt(r.gross, r.currency)}</td><td className="num">{amt(r.taxPaidByPlatform, r.currency)}</td>
                <td className="num">{amt(r.commission, r.currency)}</td><td className="num">{amt(r.commissionTax, r.currency)}</td>
                <td className="num"><b>{amt(r.expectedPayout, r.currency)}</b></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <h2>Our own riders</h2>
      <p className="sub">Deliveries by each outlet&apos;s riders. On time means at the door within the minutes promised for that area. Cash not handed in is cash riders collected that the manager hasn&apos;t marked as received.</p>
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th className="num">Orders</th><th className="num">Delivered</th><th className="num">Not delivered</th><th className="num">On time</th><th className="num">Average minutes</th><th className="num">Delivery charges</th><th className="num">Cash not handed in</th></tr></thead>
          <tbody>
            {own.map(r => (
              <tr key={r.outletId}>
                <td>{r.outlet}</td><td className="num">{r.orders}</td><td className="num">{r.delivered}</td><td className="num">{r.failed}</td>
                <td className="num">{r.delivered ? `${Math.round((r.onTime / r.delivered) * 100)}%` : "—"}</td>
                <td className="num">{r.averageMinutes ?? "—"}</td>
                <td className="num">{amt(r.fees, r.currency)}</td>
                <td className="num">{r.cashNotHandedIn ? <b>{amt(r.cashNotHandedIn, r.currency)}</b> : amt(0, r.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <h2>Rider pay</h2>
      <p className="sub">What riders earned for deliveries finished in these dates: a fixed amount per delivery plus an amount per road km (each outlet&apos;s manager sets the rates on the phone app), and every tip customers gave. Owed is not paid out yet.</p>
      <div className="scroll">
        <table>
          <thead><tr><th>Outlet</th><th>Rider</th><th className="num">Delivered</th><th className="num">Km</th><th className="num">Delivery pay</th><th className="num">Tips</th><th className="num">Paid</th><th className="num">Owed</th></tr></thead>
          <tbody>
            {pay.length === 0 && <tr><td colSpan={8} className="sub">No rider pay in these dates.</td></tr>}
            {pay.map(r => (
              <tr key={`${r.outletId}-${r.riderId}`}>
                <td>{r.outlet}</td><td>{r.rider}</td><td className="num">{r.deliveries}</td><td className="num">{r.km.toFixed(1)}</td>
                <td className="num">{amt(r.pay, r.currency)}</td><td className="num">{amt(r.tips, r.currency)}</td>
                <td className="num">{amt(r.paid, r.currency)}</td><td className="num">{r.owed ? <b>{amt(r.owed, r.currency)}</b> : amt(0, r.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <h2>Terms</h2>
      <p className="sub">Starting rates are guesses. Enter each app&apos;s contract rate.</p>
      <div className="scroll">
        <table>
          <thead><tr><th>App</th><th>Country</th><th>Commission %</th><th>Tax on commission %</th><th>App pays the order&apos;s tax</th><th>In use</th></tr></thead>
          <tbody>
            {channels.map(c => (
              <tr key={c.id}>
                <td>{c.name}</td><td>{c.countryCode}</td>
                <td><input type="number" min={0} max={60} step={0.5} defaultValue={+(c.commissionRate * 100).toFixed(2)} aria-label={`${c.name} commission`}
                  onBlur={e => { const v = Number(e.target.value) / 100; if (v !== c.commissionRate) save(c, { commissionRate: v }); }} /></td>
                <td><input type="number" min={0} max={30} step={0.5} defaultValue={+(c.commissionTaxRate * 100).toFixed(2)} aria-label={`${c.name} tax on commission`}
                  onBlur={e => { const v = Number(e.target.value) / 100; if (v !== c.commissionTaxRate) save(c, { commissionTaxRate: v }); }} /></td>
                <td><input type="checkbox" checked={c.collectsTax} onChange={e => save(c, { collectsTax: e.target.checked })} style={{ width: 20, minHeight: 20 }} aria-label={`${c.name} pays the tax`} /></td>
                <td><input type="checkbox" checked={c.active} onChange={e => save(c, { active: e.target.checked })} style={{ width: 20, minHeight: 20 }} aria-label={`${c.name} in use`} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
