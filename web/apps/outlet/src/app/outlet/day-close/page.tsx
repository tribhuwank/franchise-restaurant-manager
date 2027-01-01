"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useState } from "react";
import { Icon } from "@ng/ui/icon";
import { Empty, Loading, money2, PageHead, Pill, time, useLoad } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Method = { method: string; count: number; amount: number };
type Channel = { channel: string; orders: number; gross: number; commission: number; commissionTax: number; taxKeptByApp: number; expectedPayout: number };
type Drawer = { id: number; openedAt: string; openedBy: string; openingFloat: number; cashSales: number; cashDelivery: number; cashPrepaid: number; cashKhata: number; cashHotel: number; cashRefunds: number; paidIn: number; paidOut: number; expectedCash: number;
  closedAt: string | null; closedBy: string | null; countedCash: number | null; difference: number | null; note: string | null;
  movements: { id: number; in: boolean; amount: number; reason: string; by: string; at: string }[] };
type Z = { date: string; outlet: string; currency: string; bills: number; covers: number; gross: number; discounts: number; netSales: number; tips: number; refunds: number;
  voids: number; voidAmount: number; tax: { name: string; rate: number; taxable: number; tax: number; collectedByApps: number }; methods: Method[]; channels: Channel[];
  drawers: Drawer[]; pettyCashOut: number; pettyCashIn: number; cashOverShort: number | null; printedAt: string };

const today = () => new Date().toLocaleDateString("en-CA");

/** The end-of-day Z-report: sales, tax split, how it was paid, delivery-app commissions and payouts, the cash drawer and petty cash. Printable. */
export default function DayClosePage() {
  const { outletId: id } = useOutletScope();
  const [date, setDate] = useState(today);
  const z = useLoad<Z>(id ? `/api/outlets/${id}/z-report?date=${date}` : null);
  const d = z.data;
  if (!id || !d) return z.error ? <Empty icon="TriangleAlert" title="The day report didn't load">{z.error}</Empty> : <Loading />;
  const cur = d.currency;
  const petty = d.drawers.flatMap(x => x.movements);
  return (
    <>
      <PageHead title="Day close (Z-report)" sub="Everything for the day in one place. Print it and file it with the cash count.">
        <input type="date" className="o-btn" value={date} max={today()} onChange={e => setDate(e.target.value || today())} aria-label="Day" />
        <button type="button" className="o-btn primary" onClick={() => window.print()}><Icon name="Printer" size={17} />Print</button>
      </PageHead>
      <div className="z-paper">
        <header className="z-head"><b><BrandName /> {d.outlet}</b>
          <span>Z-report for {new Date(d.date).toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long", year: "numeric" })}</span>
          <small>Printed {new Date(d.printedAt).toLocaleString("en-IN")}</small></header>
        <div className="o-kpis">
          <div><span>Net sales (before tax)</span><b>{money2(d.netSales, cur)}</b><small>{d.bills} bills · {d.covers} covers</small></div>
          <div><span>{d.tax.name} collected</span><b>{money2(d.tax.tax, cur)}</b><small>{(d.tax.rate * 100).toFixed(0)}% on {money2(d.tax.taxable, cur)}</small></div>
          <div><span>Discounts</span><b>{money2(d.discounts, cur)}</b><small>Gross {money2(d.gross, cur)}</small></div>
          <div className={d.refunds || d.voids ? "bad" : ""}><span>Refunds and voids</span><b>{money2(d.refunds + d.voidAmount, cur)}</b><small>{d.voids} voided bills</small></div>
          <div className={d.cashOverShort == null ? "" : d.cashOverShort ? "bad" : "good"}><span>Cash over / short</span><b>{d.cashOverShort == null ? "Not counted" : money2(d.cashOverShort, cur)}</b><small>from the drawer count</small></div>
        </div>
        <div className="o-grid two">
          <section className="o-card"><h2>Paid by</h2>
            {d.methods.length === 0 ? <p className="sub">No sales.</p> : <table className="o-table"><tbody>
              {d.methods.map(m => <tr key={m.method}><td>{m.method}</td><td className="num">{m.count}</td><td className="num">{money2(m.amount, cur)}</td></tr>)}
              {d.tips > 0 && <tr><td>of which rider tips</td><td /><td className="num">{money2(d.tips, cur)}</td></tr>}</tbody></table>}
          </section>
          <section className="o-card"><h2>Tax split</h2><table className="o-table"><tbody>
            <tr><td>Sales the outlet taxed</td><td className="num">{money2(d.tax.taxable, cur)}</td></tr>
            <tr><td>{d.tax.name} at {(d.tax.rate * 100).toFixed(0)}%</td><td className="num">{money2(d.tax.tax, cur)}</td></tr>
            <tr><td>Tax collected by delivery apps (they pay it)</td><td className="num">{money2(d.tax.collectedByApps, cur)}</td></tr></tbody></table></section>
        </div>
        <section className="o-card"><h2>Delivery apps</h2>
          {d.channels.length === 0 ? <p className="sub">No delivery-app orders this day.</p> : <div className="o-scroll"><table className="o-table">
            <thead><tr><th>App</th><th className="num">Orders</th><th className="num">Gross</th><th className="num">Commission</th><th className="num">Tax on commission</th><th className="num">Tax the app keeps</th><th className="num">Payout to expect</th></tr></thead>
            <tbody>{d.channels.map(c => <tr key={c.channel}><td>{c.channel}</td><td className="num">{c.orders}</td><td className="num">{money2(c.gross, cur)}</td>
              <td className="num">{money2(c.commission, cur)}</td><td className="num">{money2(c.commissionTax, cur)}</td><td className="num">{money2(c.taxKeptByApp, cur)}</td>
              <td className="num"><b>{money2(c.expectedPayout, cur)}</b></td></tr>)}</tbody></table></div>}
          <p className="sub">Match the payout with the app&apos;s settlement report. A gap usually means a cancelled order or a penalty.</p>
        </section>
        <div className="o-grid two">
          <section className="o-card"><h2>Cash drawer</h2>
            {d.drawers.length === 0 ? <p className="sub">The drawer wasn&apos;t opened. Open it under Bills &amp; cash.</p> : d.drawers.map(x => (
              <table key={x.id} className="o-table"><tbody>
                <tr><td>Opened {time(x.openedAt)} by {x.openedBy}</td><td className="num">{money2(x.openingFloat, cur)}</td></tr>
                <tr><td>Cash sales</td><td className="num">{money2(x.cashSales, cur)}</td></tr>
                {x.cashDelivery > 0 && <tr><td>Delivery cash riders handed in</td><td className="num">{money2(x.cashDelivery, cur)}</td></tr>}
                {x.cashPrepaid !== 0 && <tr><td>Gift cards and wallet top-ups</td><td className="num">{money2(x.cashPrepaid, cur)}</td></tr>}
                {x.cashKhata > 0 && <tr><td>Khata paid in cash</td><td className="num">{money2(x.cashKhata, cur)}</td></tr>}
                {x.cashHotel !== 0 && <tr><td>Hotel guests, cash</td><td className="num">{money2(x.cashHotel, cur)}</td></tr>}
                <tr><td>Cash refunds</td><td className="num">−{money2(x.cashRefunds, cur)}</td></tr>
                <tr><td>Petty cash in / out</td><td className="num">{money2(x.paidIn, cur)} / −{money2(x.paidOut, cur)}</td></tr>
                <tr><td><b>Should be in the drawer</b></td><td className="num"><b>{money2(x.expectedCash, cur)}</b></td></tr>
                <tr><td>Counted{x.closedAt ? ` at ${time(x.closedAt)} by ${x.closedBy}` : ""}</td><td className="num">{x.countedCash == null ? <Pill tone="warn">Still open</Pill> : money2(x.countedCash, cur)}</td></tr>
                {x.difference != null && <tr><td>Difference{x.note ? `: ${x.note}` : ""}</td><td className="num"><Pill tone={x.difference === 0 ? "ok" : "bad"}>{money2(x.difference, cur)}</Pill></td></tr>}
              </tbody></table>))}
          </section>
          <section className="o-card"><h2>Petty cash</h2>
            {petty.length === 0 ? <p className="sub">No money put in or paid out.</p> : <table className="o-table"><tbody>
              {petty.map(m => <tr key={m.id}><td>{m.reason}<small>{time(m.at)} · {m.by}</small></td><td className="num">{m.in ? "" : "−"}{money2(m.amount, cur)}</td></tr>)}
              <tr><td><b>Net paid out</b></td><td className="num"><b>{money2(d.pettyCashOut - d.pettyCashIn, cur)}</b></td></tr></tbody></table>}
          </section>
        </div>
        <p className="z-sign">Manager signature ____________________ &nbsp;&nbsp; Cash counted by ____________________</p>
      </div>
    </>
  );
}
