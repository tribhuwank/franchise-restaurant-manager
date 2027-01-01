"use client";
import { BrandName } from "@ng/ui/brand-boot";
import { useEffect, useState } from "react";
import { call } from "@ng/ui/api";
import { complaintNotes, DraftButton } from "@ng/ui/assistant";
import { Icon } from "@ng/ui/icon";
import { dayLabel, Empty, Loading, money, money2, PageHead, Pill, Sheet, Tabs, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Row = { id: number; phone: string; name: string | null; points: number; wallet: number; orders: number; spent: number; lastOrderAt: string | null; marketingOptIn: boolean; openComplaints: number };
type Rating = { orderNumber: number; food: number; rider: number | null; comment: string | null; customer: string | null; at: string };
type Book = { currency: string; members: number; newThisMonth: number; regulars: number; optedIn: number; foodStars: number | null; riderStars: number | null; ratings: number; list: Row[]; recentRatings: Rating[] };
type Profile = { customer: { id: number; phone: string; name: string | null; points: number; pointsValue: number; canRedeem: boolean; marketingOptIn: boolean };
  currency: string; wallet: number; orders: number; spent: number; averageBill: number; favourite: string | null; firstOrderAt: string | null;
  recentOrders: { id: number; number: number; at: string; type: string; status: string; method: string; total: number; items: string; pointsEarned: number; pointsRedeemed: number }[];
  points: { points: number; reason: string; createdAt: string }[]; complaints: { code: string; category: string; status: string; at: string; resolution: string | null }[]; ratings: Rating[] };
type Note = { id: number; public: boolean; fromCustomer: boolean; author: string | null; text: string; at: string };
type Complaint = { id: number; code: string; orderNumber: number | null; name: string; phone: string | null; channel: string; category: string; details: string; urgent: boolean;
  status: string; assignedTo: string | null; createdAt: string; dueAt: string; overdue: boolean; hoursOpen: number; resolution: string | null; remedy: string | null;
  remedyAmount: number | null; currency: string; satisfied: boolean | null; notes: Note[] };
type Complaints = { open: Complaint[]; recent: Complaint[]; overdue: number; categories: string[]; remedies: string[]; maxGoodwill: number; currency: string };

const TABS = ["Customers", "Complaints", "Ratings"] as const;
const SORTS = [["recent", "Last visit"], ["spent", "Spent most"], ["orders", "Most orders"], ["points", "Most points"]] as const;
const stars = (n: number) => "★★★★★".slice(0, Math.round(n)) + "☆☆☆☆☆".slice(0, 5 - Math.round(n));

/** The outlet's own customers: loyalty members who eat here, their points and wallet, complaints to answer and what guests rate the food. */
export default function CustomersPage() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const regulars = !!id && scope.has("Regulars");
  const [tab, setTab] = useState<(typeof TABS)[number]>("Customers");
  const toast = useToast();
  const complaints = useLoad<Complaints>(regulars ? `/api/outlets/${id}/complaints` : null, 60_000);
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  return (
    <>
      <PageHead title="Customers" sub={regulars ? "Loyalty members who eat here, complaints to answer and what guests think of the food." : "The people who eat here, what they order and what they spend."}>
        {regulars && <Tabs tabs={TABS} value={tab} onChange={setTab} label="Customers" counts={{ Complaints: complaints.data?.open.length }} />}
      </PageHead>
      {id && tab === "Customers" && <Members outletId={id} regulars={regulars} toast={toast} />}
      {id && tab === "Complaints" && <ComplaintsView outletId={id} data={complaints} toast={toast} />}
      {id && tab === "Ratings" && <Ratings outletId={id} />}
      {toast.node}
    </>
  );
}

type T = ReturnType<typeof useToast>;

function Members({ outletId, regulars, toast }: { outletId: number; regulars: boolean; toast: T }) {
  const [q, setQ] = useState("");
  const [sort, setSort] = useState("recent");
  const [open, setOpen] = useState<number | null>(null);
  // The header search sends people here with ?q=.
  useEffect(() => {
    const v = new URLSearchParams(window.location.search).get("q");
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (v) setQ(v);
  }, []);
  const book = useLoad<Book>(`/api/outlets/${outletId}/customer-book?sort=${sort}${q.trim() ? `&q=${encodeURIComponent(q.trim())}` : ""}`);
  const b = book.data;
  return (
    <>
      {b && (
        <div className="o-kpis">
          <div><span>{regulars ? "Members" : "People"} who eat here</span><b>{b.members}</b><small>{b.newThisMonth} new in 30 days</small></div>
          <div><span>Regulars</span><b>{b.regulars}</b><small>3 or more orders</small></div>
          {regulars && <><div><span>Happy to get offers</span><b>{b.optedIn}</b><small>said yes to messages</small></div>
          <div><span>Food rating</span><b>{b.foodStars ?? "–"}{b.foodStars ? <small> / 5</small> : null}</b><small>{b.ratings} ratings in 90 days</small></div></>}
        </div>
      )}
      <section className="o-card">
        <div className="o-card-head">
          <div><h2>{regulars ? "Members" : "Customers"}</h2><p>Customers join when the till or website takes their phone number.</p></div>
          <div className="o-head-actions">
            <label className="o-search"><Icon name="Search" size={16} /><input value={q} onChange={e => setQ(e.target.value)} placeholder="Name or phone" aria-label="Find a customer" /></label>
            <select className="o-input" value={sort} onChange={e => setSort(e.target.value)} aria-label="Sort">{SORTS.filter(([k]) => regulars || k !== "points").map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
          </div>
        </div>
        {!b ? <Loading /> : b.list.length === 0 ? <Empty icon="Users" title={q ? "Nobody matches" : regulars ? "No members yet" : "No customers yet"}>{q ? "Check the number, or search by name." : regulars ? "Ask for a phone number at the till so guests earn points." : "Ask for a phone number at the till to see who comes back."}</Empty> : (
          <div className="o-scroll"><table className="o-table stack">
            <thead><tr><th>Customer</th><th className="num">Orders</th><th className="num">Spent here</th>{regulars && <><th className="num hide-sm">Points</th><th className="num hide-sm">Wallet</th></>}<th className="hide-sm">Last visit</th></tr></thead>
            <tbody>{b.list.map(r => (
              <tr key={r.id} className="click" onClick={() => setOpen(r.id)}>
                <td><b>{r.name ?? "No name"}</b><small>{r.phone}{regulars && r.openComplaints ? " · open complaint" : ""}</small></td>
                <td className="num">{r.orders}</td><td className="num">{money(r.spent, b.currency)}</td>
                {regulars && <><td className="num hide-sm">{r.points}</td><td className="num hide-sm">{r.wallet ? money(r.wallet, b.currency) : "–"}</td></>}
                <td className="hide-sm">{r.lastOrderAt ? dayLabel(r.lastOrderAt) : "–"}</td>
              </tr>
            ))}</tbody>
          </table></div>
        )}
      </section>
      {open && <ProfileSheet outletId={outletId} regulars={regulars} customerId={open} onClose={() => setOpen(null)} toast={toast} onChanged={() => book.reload()} />}
    </>
  );
}

function ProfileSheet({ outletId, regulars, customerId, onClose, toast, onChanged }: { outletId: number; regulars: boolean; customerId: number; onClose: () => void; toast: T; onChanged: () => void }) {
  const p = useLoad<Profile>(`/api/outlets/${outletId}/customer-book/${customerId}`);
  const [topUp, setTopUp] = useState("");
  const [method, setMethod] = useState("Cash");
  const d = p.data;
  const doTopUp = () => call(`/api/outlets/${outletId}/wallet/${customerId}/top-up`, { method: "POST", body: JSON.stringify({ amount: Number(topUp), paymentMethod: method }) })
    .then(() => { toast.show("Wallet topped up"); setTopUp(""); p.reload(); onChanged(); }).catch(toast.fail);
  return (
    <Sheet title={d ? (d.customer.name ?? d.customer.phone) : "Customer"} onClose={onClose} wide>
      {!d ? <Loading /> : (
        <>
          <div className="o-kv">
            <div><span>Phone</span><b><a href={`tel:${d.customer.phone}`}>{d.customer.phone}</a></b></div>
            <div><span>Orders here</span><b>{d.orders}</b></div>
            <div><span>Spent here</span><b>{money(d.spent, d.currency)}</b></div>
            <div><span>Average bill</span><b>{money(d.averageBill, d.currency)}</b></div>
            <div><span>Favourite</span><b>{d.favourite ?? "–"}</b></div>
            <div><span>Customer since</span><b>{d.firstOrderAt ? dayLabel(d.firstOrderAt) : "–"}</b></div>
            {regulars && <><div><span>Points</span><b>{d.customer.points}</b><small style={{ display: "block", color: "var(--mute)" }}>worth {money(d.customer.pointsValue, d.currency)}</small></div>
            <div><span>Offers by message</span><b>{d.customer.marketingOptIn ? "Yes" : "No"}</b></div></>}
          </div>
          <div className="o-grid two">
            <div className="o-recipe-sec">
              <h3>Recent orders</h3>
              <div className="o-list">{d.recentOrders.map(o => (
                <div key={o.id} className="o-item"><div><b>#{o.number} · {money2(o.total, d.currency)}</b><small>{when(o.at)} · {o.method}{o.pointsEarned ? ` · +${o.pointsEarned} pts` : ""}{o.pointsRedeemed ? ` · −${o.pointsRedeemed} pts` : ""}</small><small>{o.items}</small></div>
                  {o.status === "Cancelled" && <Pill tone="bad">Voided</Pill>}</div>
              ))}</div>
            </div>
            {regulars && <div style={{ display: "grid", gap: 14, alignContent: "start" }}>
              <div className="o-recipe-sec">
                <h3>Wallet: {money2(d.wallet, d.currency)}</h3>
                <div className="o-form">
                  <div className="row">
                    <input className="o-input" inputMode="decimal" value={topUp} onChange={e => setTopUp(e.target.value)} placeholder="Top-up amount" aria-label="Top-up amount" />
                    <select className="o-input" value={method} onChange={e => setMethod(e.target.value)} aria-label="Paid by"><option>Cash</option><option>Card</option></select>
                  </div>
                  <button type="button" className="o-btn primary" disabled={!(Number(topUp) > 0)} onClick={doTopUp}>Add {topUp ? money(Number(topUp), d.currency) : "money"} to the wallet</button>
                  <span className="hint">The customer spends it at any <BrandName /> outlet in the country. It can&apos;t be cashed out.</span>
                </div>
              </div>
              <div className="o-recipe-sec">
                <h3>Points history</h3>
                {d.points.length === 0 ? <p className="sub">No points yet.</p> : d.points.slice(0, 8).map((x, i) => <div key={i} className="o-sums" style={{ padding: 0 }}><div><span>{x.reason} · {dayLabel(x.createdAt)}</span><b>{x.points > 0 ? "+" : ""}{x.points}</b></div></div>)}
              </div>
              {(d.complaints.length > 0 || d.ratings.length > 0) && (
                <div className="o-recipe-sec">
                  <h3>Feedback</h3>
                  {d.ratings.map(r => <p key={r.orderNumber} className="sub" style={{ margin: 0 }}><span className="o-stars">{stars(r.food)}</span> #{r.orderNumber}{r.comment ? ` · “${r.comment}”` : ""}</p>)}
                  {d.complaints.map(c => <p key={c.code} className="sub" style={{ margin: 0 }}>{c.category} · {c.status} · {dayLabel(c.at)}{c.resolution ? ` · ${c.resolution}` : ""}</p>)}
                </div>
              )}
            </div>}
          </div>
        </>
      )}
    </Sheet>
  );
}

function ComplaintsView({ outletId, data, toast }: { outletId: number; data: ReturnType<typeof useLoad<Complaints>>; toast: T }) {
  const [open, setOpen] = useState<Complaint | null>(null);
  const [reply, setReply] = useState("");
  const [isPublic, setPublic] = useState(true);
  const [resolution, setResolution] = useState("");
  const [remedy, setRemedy] = useState("None");
  const [amount, setAmount] = useState("");
  const d = data.data;
  if (!d) return data.error ? <p className="err">{data.error}</p> : <Loading />;
  const post = (path: string, body: object, label: string) => call(`/api/outlets/${outletId}/complaints/${open!.id}/${path}`, { method: "POST", body: JSON.stringify(body) })
    .then(async () => { toast.show(label); await data.reload(); setReply(""); if (path === "resolve") setOpen(null); }).catch(toast.fail);
  const current = open ? [...d.open, ...d.recent].find(c => c.id === open.id) ?? open : null;

  return (
    <div className="o-grid split">
      <section className="o-card">
        <div className="o-card-head"><div><h2>To answer</h2><p>Reply within the target time. Urgent ones first.</p></div>{d.overdue > 0 && <Pill tone="bad">{d.overdue} past target</Pill>}</div>
        {d.open.length === 0 ? <Empty icon="Check" title="No open complaints">Nicely done. New ones from the website, phone and low ratings land here.</Empty> : (
          <div className="o-list">{d.open.map(c => (
            <button key={c.id} type="button" className={`o-item${c.overdue || c.urgent ? " urgent" : ""}`} style={{ font: "inherit", textAlign: "left", cursor: "pointer" }} onClick={() => setOpen(c)}>
              <div><b>{c.name} · {c.category}</b><small>{c.details}</small><small>{c.channel}{c.orderNumber ? ` · order #${c.orderNumber}` : ""} · {c.hoursOpen} h open{c.assignedTo ? ` · with ${c.assignedTo}` : ""}</small></div>
              {c.overdue ? <Pill tone="bad">Late</Pill> : c.urgent ? <Pill tone="warn">Urgent</Pill> : <Pill tone="info">{c.status === "InProgress" ? "Replied" : "New"}</Pill>}
            </button>
          ))}</div>
        )}
      </section>
      <section className="o-card">
        <div className="o-card-head"><h2>Recently closed</h2></div>
        {d.recent.length === 0 ? <Empty icon="Inbox" title="Nothing closed yet" /> : <div className="o-list">{d.recent.slice(0, 10).map(c => (
          <div key={c.id} className="o-item"><div><b>{c.name} · {c.category}</b><small>{c.resolution}{c.remedy && c.remedy !== "None" ? ` · ${c.remedy}${c.remedyAmount ? ` ${money(c.remedyAmount, c.currency)}` : ""}` : ""}</small></div>
            {c.satisfied === true ? <Pill tone="ok">Happy</Pill> : c.satisfied === false ? <Pill tone="bad">Unhappy</Pill> : null}</div>
        ))}</div>}
      </section>
      {current && (
        <Sheet title={`${current.name}: ${current.category}`} onClose={() => setOpen(null)} wide>
          <p style={{ margin: 0 }}>{current.details}</p>
          <p className="sub" style={{ margin: 0 }}>{current.channel} · {when(current.createdAt)} · reply by {when(current.dueAt)}{current.phone ? <> · <a href={`tel:${current.phone}`}>{current.phone}</a></> : null}</p>
          <div className="o-list">{current.notes.map(n => (
            <div key={n.id} className="o-item" style={{ background: n.fromCustomer ? "var(--soft)" : undefined }}>
              <div><b>{n.fromCustomer ? current.name : n.author ?? "Staff"}{!n.public && " (staff only)"}</b><small>{when(n.at)}</small><span>{n.text}</span></div></div>
          ))}</div>
          <div className="o-form">
            <label>Reply <textarea rows={3} value={reply} onChange={e => setReply(e.target.value)} placeholder="Sorry about that. We've…" /></label>
            <DraftButton key={current.id} kind="ComplaintReply" notes={complaintNotes(current, reply)} onText={setReply} />
            <div className="o-choice">
              <button type="button" aria-pressed={isPublic} onClick={() => setPublic(true)}>Send to customer</button>
              <button type="button" aria-pressed={!isPublic} onClick={() => setPublic(false)}>Staff note only</button>
            </div>
            <button type="button" className="o-btn" disabled={!reply.trim()} onClick={() => post("notes", { text: reply, public: isPublic }, isPublic ? "Reply sent" : "Note saved")}>Save reply</button>
          </div>
          <div className="o-recipe-sec">
            <h3>Close it</h3>
            <div className="o-form">
              <label>What we did <input value={resolution} onChange={e => setResolution(e.target.value)} placeholder="Replaced the dish and apologised" /></label>
              <div className="row">
                <label>Make good <select value={remedy} onChange={e => setRemedy(e.target.value)}>{d.remedies.map(r => <option key={r}>{r}</option>)}</select></label>
                {remedy !== "None" && <label>Amount <input inputMode="decimal" value={amount} onChange={e => setAmount(e.target.value)} placeholder={`up to ${d.maxGoodwill}`} /></label>}
              </div>
              <button type="button" className="o-btn primary" disabled={!resolution.trim()} onClick={() => post("resolve", { resolution, remedy, amount: remedy === "None" ? null : Number(amount) || null }, "Complaint closed")}>Close complaint</button>
            </div>
          </div>
        </Sheet>
      )}
    </div>
  );
}

function Ratings({ outletId }: { outletId: number }) {
  const book = useLoad<Book>(`/api/outlets/${outletId}/customer-book`);
  const b = book.data;
  if (!b) return <Loading />;
  return (
    <section className="o-card">
      <div className="o-card-head"><div><h2>What guests said</h2><p>Website and delivery customers rate the food and the rider after their order. Two stars or less opens a complaint by itself.</p></div>
        <div className="o-head-actions"><Pill tone="info">Food {b.foodStars ?? "–"} ★</Pill><Pill tone="info">Riders {b.riderStars ?? "–"} ★</Pill></div></div>
      {b.recentRatings.length === 0 ? <Empty icon="Star" title="No ratings yet">They arrive after website and delivery orders.</Empty> : (
        <div className="o-list">{b.recentRatings.map(r => (
          <div key={r.orderNumber} className={`o-item${r.food <= 2 ? " urgent" : ""}`}>
            <span className="o-stars" style={{ fontSize: 18 }}>{stars(r.food)}</span>
            <div><b>{r.customer ?? "Guest"} · order #{r.orderNumber}</b><small>{when(r.at)}{r.rider ? ` · rider ${r.rider}★` : ""}</small>{r.comment && <span>“{r.comment}”</span>}</div>
          </div>
        ))}</div>
      )}
    </section>
  );
}
