"use client";
import { useAssistant } from "@ng/ui/assistant";
import { useBrandName } from "@ng/ui/brand-boot";
import { useEffect, useMemo, useState, useRef } from "react";
import { call } from "@ng/ui/api";
import { Icon } from "@ng/ui/icon";
import { Empty, initials, Loading, money, money2, PageHead, Sheet, time, useLoad, useToast } from "@ng/ui/outlet-kit";
import { CASH, PayMethod, payBody, payReady, payWords, type Pay } from "@ng/ui/pay-method";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Brief = { id: number | null; name: string; tier: string; vip: boolean; allergies: string[] };
type Table = { id: number; name: string; seats: number; area: string; state: "Free" | "Seated" | "InKitchen" | "Served" | "Billing"; tabId: number | null; covers: number;
  openedAt: string | null; minutes: number; total: number; guest: Brief | null; call: string | null; note: string | null };
type QueueItem = { kind: "Waitlist" | "Booking"; id: number; name: string; phone: string | null; party: number; at: string; minutes: number; quoteMinutes: number | null;
  note: string | null; guest: Brief | null; status: string };
type PipeOrder = { id: number; number: number; type: string; stage: "Ordered" | "Firing" | "Plated" | "Served"; tableName: string | null; tabId: number | null; at: string;
  minutes: number; items: string; itemCount: number; total: number; note: string | null; guest: string | null; channel: string | null };
type Board = { currency: string; countryCode: string; areas: string[]; tables: Table[]; queue: QueueItem[]; orders: PipeOrder[];
  kpis: { activeGuests: number; tablesBusy: number; tablesFree: number; avgSpendPerCover: number; vipShare: number; activeOrders: number; pointsRedeemedToday: number; avgTurnMinutes: number; salesToday: number } };
type Guest = { id: number; name: string; phone: string; tier: string; vip: boolean; allergies: string[]; preferences: string | null; note: string | null; visits: number;
  points: number; pointsValue: number; canRedeem: boolean; spent: number; orders: number; lastVisitAt: string | null; favourites: { menuItemId: number; name: string; times: number }[] };
type Dish = { id: number; name: string; category: string; price: number; currency: string; available: boolean; allergens: string[] | null; diet: string | null; spice: number | null };
type Tip = { kind: string; title: string; text: string; dishIds: number[]; whatsApp: string | null };
type Concierge = { source: "rules"; tips: Tip[]; answer: string | null };
type Quote = { subtotal: number; tax: number; total: number };
type Line = { dish: Dish; qty: number; override: boolean };

const ALLERGENS = ["Gluten", "Dairy", "Egg", "Nuts", "Peanuts", "Soy", "Sesame", "Fish", "Shellfish", "Mustard"];
const QUEUE_FILTERS = ["All", "Seated", "Waitlist", "Bookings", "VIPs"] as const;
const STAGES = ["Ordered", "Firing", "Plated", "Served"] as const;
/** The kitchen's name for each stage. */
const FROM = { Ordered: "New", Firing: "Preparing", Plated: "Ready", Served: "Served" } as const;
const NEXT: Record<string, string> = { Ordered: "Start firing", Firing: "Mark plated", Plated: "Served at table" };
const PACING = ["All together", "Course 1: starters now", "Course 2: mains on call", "Dessert on call"] as const;
const STATE_LABEL: Record<Table["state"], string> = { Free: "Free", Seated: "Seated", InKitchen: "In kitchen", Served: "Served", Billing: "Bill" };
const tierTone = (t: string) => t === "Platinum" ? "plat" : t === "Gold" ? "gold" : t === "Regular" ? "reg" : "new";
const wa = (cc: string, phone: string, text: string) => `https://wa.me/${cc === "NP" ? "977" : "91"}${phone}?text=${encodeURIComponent(text)}`;

/** Guests & floor: the live floor, who is waiting, each guest's allergies and likes, an allergy-safe order builder, the order pipeline and a concierge. */
export default function CrmPage() {
  const { outletId: id, outlet, has } = useOutletScope();
  const board = useLoad<Board>(id ? `/api/outlets/${id}/crm` : null, 15000);
  const menu = useLoad<Dish[]>(id ? `/api/outlets/${id}/menu` : null);
  const toast = useToast();
  const [zone, setZone] = useState("All");
  const [tableId, setTableId] = useState<number | null>(null);
  const [guestId, setGuestId] = useState<number | null>(null);
  const [guest, setGuest] = useState<Guest | null>(null);
  const [seat, setSeat] = useState<Table | null>(null);
  const [walkIn, setWalkIn] = useState(false);
  const [editing, setEditing] = useState(false);
  const [billing, setBilling] = useState<Table | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [note, setNote] = useState("");
  const [pacing, setPacing] = useState<(typeof PACING)[number]>("All together");
  const [quote, setQuote] = useState<Quote | null>(null);
  const [firing, setFiring] = useState(false);
  const [, setNow] = useState(() => new Date());
  // Redraw every half minute so waiting times stay right.
  useEffect(() => { const t = setInterval(() => setNow(new Date()), 30000); return () => clearInterval(t); }, []);

  const b = board.data;
  const cur = b?.currency ?? "NPR";
  const cc = b?.countryCode ?? outlet?.countryCode ?? "NP";
  const table = b?.tables.find(t => t.id === tableId) ?? null;

  // The guest card follows the table picked on the floor, or a guest picked from the queue.
  const wantGuest = guestId ?? table?.guest?.id ?? null;
  useEffect(() => {
    if (!id || !wantGuest) return;
    let live = true;
    call<Guest>(`/api/outlets/${id}/guests/${wantGuest}`).then(g => { if (live) setGuest(g); }).catch(() => { if (live) setGuest(null); });
    return () => { live = false; };
  }, [id, wantGuest]);
  const shownGuest = wantGuest && guest?.id === wantGuest ? guest : null;
  const guard = shownGuest?.allergies ?? table?.guest?.allergies ?? [];

  const pick = (t: Table) => {
    if (t.state === "Free") { setSeat(t); return; }
    setTableId(t.id); setGuestId(null); setLines([]); setQuote(null);
    setNote(t.guest?.allergies.length ? `Allergy: ${t.guest.allergies.join(", ")}.` : "");
  };
  const reQuote = (next: Line[]) => {
    setLines(next);
    if (!id || next.length === 0) { setQuote(null); return; }
    call<Quote>(`/api/shop/outlets/${id}/quote`, { method: "POST", body: JSON.stringify({ lines: next.map(l => ({ menuItemId: l.dish.id, quantity: l.qty })), zoneId: null }) })
      .then(setQuote).catch(() => setQuote(null));
  };
  const add = (d: Dish, override = false) => {
    if (!d.available) { toast.show(`${d.name} is switched off today.`, true); return; }
    const has = lines.find(l => l.dish.id === d.id);
    reQuote(has ? lines.map(l => l.dish.id === d.id ? { ...l, qty: l.qty + 1, override: l.override || override } : l) : [...lines, { dish: d, qty: 1, override }]);
    if (override) setNote(n => `${n} ${d.name}: allergy override agreed with guest.`.trim());
  };
  const fire = async () => {
    if (!id || !table?.tabId || lines.length === 0) return;
    setFiring(true);
    const kitchenNote = [pacing !== "All together" ? pacing : "", note.trim()].filter(Boolean).join(" · ");
    try {
      await call(`/api/outlets/${id}/orders`, { method: "POST", body: JSON.stringify({ type: "DineIn", paymentMethod: "Tab", tabId: table.tabId,
        lines: lines.map(l => ({ menuItemId: l.dish.id, quantity: l.qty })), note: kitchenNote || null, clientOrderId: crypto.randomUUID() }) });
      toast.show(`Sent to the kitchen for ${table.name}`);
      setLines([]); setQuote(null); setNote(guard.length ? `Allergy: ${guard.join(", ")}.` : "");
      board.reload();
    } catch (e) { toast.fail(e); } finally { setFiring(false); }
  };
  const advance = (o: PipeOrder) => call(`/api/outlets/${id}/orders/${o.id}/advance?from=${FROM[o.stage]}`, { method: "POST" })
    .then(() => { toast.show(`#${o.number} is ${NEXT[o.stage].toLowerCase()}`); board.reload(); }).catch(toast.fail);

  if (!id) return <Loading />;
  if (!b) return board.error ? <Empty icon="TriangleAlert" title="Guests & floor didn't load">{board.error}</Empty> : <Loading what="Loading the floor" />;

  return (
    <div className="crm">
      <PageHead title="Guests & floor" sub={<>{b.kpis.tablesBusy} of {b.kpis.tablesBusy + b.kpis.tablesFree} tables in use · a table turns in about {b.kpis.avgTurnMinutes} min</>}>
        <button type="button" className="o-btn primary" onClick={() => setWalkIn(true)}><Icon name="UserPlus" size={18} />Walk-in</button>
      </PageHead>
      <section className="o-kpis" aria-label="Service right now">
        <div><span>Guests in</span><b>{b.kpis.activeGuests}</b></div>
        <div><span>Active orders</span><b>{b.kpis.activeOrders}</b></div>
        <div><span>Spend per cover</span><b>{money(b.kpis.avgSpendPerCover, cur)}</b></div>
        <div><span>VIP / repeat</span><b>{b.kpis.vipShare}%</b></div>
        {has("Regulars") && <div><span>Points used today</span><b>{b.kpis.pointsRedeemedToday.toLocaleString("en-IN")}</b></div>}
      </section>

      <div className="crm-cols">
        <div className="crm-col">
          <section className="o-card" aria-labelledby="floor-h">
            <div className="o-card-head"><h2 id="floor-h">Live floor</h2>
              <div className="crm-legend"><span className="s-free">Free</span><span className="s-seated">Seated</span><span className="s-kitchen">In kitchen</span><span className="s-served">Served</span><span className="s-bill">Bill</span></div></div>
            <div className="o-chips" role="tablist" aria-label="Zone">
              {["All", ...b.areas].map(z => <button key={z} type="button" role="tab" aria-selected={zone === z} onClick={() => setZone(z)}>{z}</button>)}
            </div>
            {b.tables.length === 0 ? <Empty icon="Armchair" title="No tables yet">Add tables under Tables &amp; bookings, Set up.</Empty> :
              <div className="crm-floor">
                {b.tables.filter(t => zone === "All" || t.area === zone).map(t => (
                  <button key={t.id} type="button" className={`crm-table st-${t.state}${t.id === tableId ? " on" : ""}`} onClick={() => pick(t)}
                    aria-label={`${t.name}, ${STATE_LABEL[t.state]}${t.guest ? `, ${t.guest.name}` : ""}`}>
                    <span className="crm-t-top"><b>{t.name}</b><small>{t.state === "Free" ? `${t.seats} seats` : `${t.covers}/${t.seats}`}</small></span>
                    {t.guest ? <span className="crm-t-guest">{t.guest.vip && <Icon name="Crown" size={13} />}{t.guest.name}</span> : <span className="crm-t-guest mute">{STATE_LABEL[t.state]}</span>}
                    <span className="crm-t-foot">
                      {t.guest?.allergies.length ? <em className="alg" title={t.guest.allergies.join(", ")}><Icon name="TriangleAlert" size={12} />{t.guest.allergies[0]}</em> : <span />}
                      {t.state !== "Free" && <small>{t.minutes}m · {money(t.total, cur)}</small>}
                    </span>
                    {t.call && <i className="crm-call">{t.call === "bill" ? "Bill!" : "Call"}</i>}
                  </button>
                ))}
              </div>}
          </section>

          <Queue board={b} onPickTable={t => pick(t)} onPickGuest={gid => { setGuestId(gid); }} outletId={id} reload={board.reload} toast={toast} />

          <GuestCard guest={shownGuest} brief={table?.guest ?? null} table={table} cur={cur} cc={cc} outletName={outlet?.name ?? ""}
            onEdit={() => setEditing(true)} onBill={() => table && setBilling(table)} />
        </div>

        <div className="crm-col">
          <Catalog dishes={menu.data} guard={guard} favourites={shownGuest?.favourites.map(f => f.menuItemId) ?? []} onAdd={add} cur={cur} target={table} />
          <section className="crm-builder" aria-labelledby="builder-h">
            <div className="crm-builder-head"><div><h2 id="builder-h">Order builder</h2>
              <small>{table?.tabId ? `For ${table.name}${table.guest ? ` · ${table.guest.name}` : ""}` : "Pick a seated table on the floor"}</small></div>
              {lines.length > 0 && <button type="button" className="o-btn small" onClick={() => reQuote([])}>Clear</button>}</div>
            <label className="crm-field"><span>Course pacing</span>
              <select value={pacing} onChange={e => setPacing(e.target.value as typeof pacing)}>{PACING.map(p => <option key={p}>{p}</option>)}</select></label>
            {lines.length === 0 ? <p className="crm-hint">Add dishes from the menu. Dishes that clash with the guest&apos;s allergies are marked.</p> :
              <ul className="crm-lines">
                {lines.map(l => (
                  <li key={l.dish.id} className={l.override ? "over" : ""}>
                    <div><b>{l.dish.name}</b><small>{money2(l.dish.price, cur)} each{l.override ? " · allergy override" : ""}</small></div>
                    <span className="o-qty">
                      <button type="button" aria-label={`One less ${l.dish.name}`} onClick={() => reQuote(lines.map(x => x.dish.id === l.dish.id ? { ...x, qty: x.qty - 1 } : x).filter(x => x.qty > 0))}><Icon name="Minus" size={14} /></button>
                      <b>{l.qty}</b>
                      <button type="button" aria-label={`One more ${l.dish.name}`} onClick={() => add(l.dish)}><Icon name="Plus" size={14} /></button>
                    </span>
                  </li>
                ))}
              </ul>}
            <label className="crm-field"><span>Chef &amp; allergy notes</span>
              <textarea rows={2} maxLength={180} value={note} onChange={e => setNote(e.target.value)} placeholder="Separate prep board, sauce on the side, no onion…" /></label>
            {quote && <dl className="crm-total"><dt>Subtotal</dt><dd>{money2(quote.subtotal, cur)}</dd><dt>Tax</dt><dd>{money2(quote.tax, cur)}</dd><dt>Total</dt><dd>{money2(quote.total, cur)}</dd></dl>}
            <button type="button" className="o-btn primary big" disabled={!table?.tabId || lines.length === 0 || firing} onClick={fire}>
              <Icon name="Flame" size={18} />{firing ? "Sending…" : "Fire order to kitchen"}</button>
          </section>
        </div>

        <div className="crm-col">
          {/* The key starts it afresh for each guest, so an answer about one never shows beside another. */}
          <ConciergePanel key={`${wantGuest}-${table?.tabId ?? 0}`} outletId={id} customerId={wantGuest} tabId={table?.tabId ?? null} dishes={menu.data ?? []}
            onAdd={d => add(d)} onNote={t => setNote(n => `${n} ${t}`.trim())} />
          <Pipeline orders={b.orders} cur={cur} onAdvance={advance} />
        </div>
      </div>

      {seat && <SeatSheet table={seat} outletId={id} cc={cc} onClose={() => setSeat(null)} onDone={t => { setSeat(null); board.reload().then(() => { setTableId(t); }); toast.show("Seated"); }} />}
      {walkIn && <WalkInSheet board={b} outletId={id} onClose={() => setWalkIn(false)} onDone={msg => { setWalkIn(false); board.reload(); toast.show(msg); }} />}
      {editing && shownGuest && <EditGuest guest={shownGuest} outletId={id} onClose={() => setEditing(false)} onSaved={g => { setGuest(g); setEditing(false); board.reload(); toast.show("Guest saved"); }} />}
      {billing && <BillSheet table={billing} guest={shownGuest} outletId={id} cur={cur} onClose={() => setBilling(null)}
        onDone={() => { setBilling(null); setTableId(null); board.reload(); toast.show(`${billing.name} paid and free again`); }} />}
      {toast.node}
    </div>
  );
}

function Queue({ board, onPickTable, onPickGuest, outletId, reload, toast }: { board: Board; onPickTable: (t: Table) => void; onPickGuest: (id: number) => void;
  outletId: number; reload: () => Promise<void>; toast: ReturnType<typeof useToast> }) {
  const brand = useBrandName();
  const [filter, setFilter] = useState<(typeof QUEUE_FILTERS)[number]>("All");
  const [q, setQ] = useState("");
  type Row = { key: string; name: string; brief: Brief | null; party: number; sub: string; table?: Table; item?: QueueItem };
  const rows: Row[] = [
    ...board.tables.filter(t => t.tabId).map(t => ({ key: `t${t.id}`, name: t.guest?.name ?? `Guests at ${t.name}`, brief: t.guest, party: t.covers, sub: `${t.name} · ${t.minutes} min`, table: t })),
    ...board.queue.map(x => ({ key: `${x.kind}${x.id}`, name: x.name, brief: x.guest, party: x.party,
      sub: x.kind === "Waitlist" ? `Waiting ${x.minutes} min${x.quoteMinutes != null ? ` of ${x.quoteMinutes}` : ""}` : `Booked ${time(x.at)}`, item: x })),
  ];
  const term = q.trim().toLowerCase();
  const shown = rows.filter(r => (filter === "All" || (filter === "Seated" && r.table) || (filter === "Waitlist" && r.item?.kind === "Waitlist")
      || (filter === "Bookings" && r.item?.kind === "Booking") || (filter === "VIPs" && (r.brief?.vip || r.brief?.tier === "Gold" || r.brief?.tier === "Platinum")))
    && (!term || r.name.toLowerCase().includes(term) || r.brief?.allergies.some(a => a.toLowerCase().includes(term)) || r.brief?.tier.toLowerCase() === term));
  const free = board.tables.filter(t => t.state === "Free");
  const seatAt = (x: QueueItem) => {
    const t = free.filter(f => f.seats >= x.party).sort((a, b) => a.seats - b.seats)[0] ?? free[0];
    if (!t) { toast.show("No free table right now.", true); return; }
    call(`/api/outlets/${outletId}/${x.kind === "Waitlist" ? "waitlist" : "bookings"}/${x.id}/seat`, { method: "POST", body: JSON.stringify({ tableId: t.id }) })
      .then(() => { toast.show(`Seated ${x.name} at ${t.name}`); reload(); }).catch(toast.fail);
  };
  return (
    <section className="o-card" aria-labelledby="queue-h">
      <div className="o-card-head"><h2 id="queue-h">Guests &amp; waitlist</h2><span className="o-count">{rows.length}</span></div>
      <label className="o-search-box"><Icon name="Search" size={16} /><input value={q} onChange={e => setQ(e.target.value)} placeholder="Name, allergy or tier" aria-label="Search guests" /></label>
      <div className="o-chips" role="tablist" aria-label="Show">
        {QUEUE_FILTERS.map(f => <button key={f} type="button" role="tab" aria-selected={filter === f} onClick={() => setFilter(f)}>{f}</button>)}
      </div>
      {shown.length === 0 ? <p className="crm-hint">Nobody here.</p> :
        <ul className="crm-queue">
          {shown.map(r => (
            <li key={r.key}>
              <button type="button" className="crm-q-main" onClick={() => r.table ? onPickTable(r.table) : r.brief?.id && onPickGuest(r.brief.id)}>
                <span className="crm-q-name"><b>{r.name}</b>{r.brief && r.brief.tier !== "Guest" && <span className={`crm-tier ${tierTone(r.brief.tier)}`}>{r.brief.tier}</span>}
                  {r.brief?.vip && <Icon name="Crown" size={14} className="crm-crown" />}</span>
                <small>Party of {r.party} · {r.sub}{r.brief?.allergies.length ? <em className="alg"> · {r.brief.allergies.join(", ")}</em> : null}</small>
              </button>
              {r.table ? <span className="crm-q-table">{r.table.name}</span> :
                <span className="crm-q-acts">
                  {r.item?.phone && <a className="o-btn small" href={wa(board.countryCode, r.item.phone, `Hi ${r.name}, your table at ${brand} is nearly ready.`)} target="_blank" rel="noreferrer" aria-label={`WhatsApp ${r.name}`}><Icon name="MessageCircle" size={15} /></a>}
                  <button type="button" className="o-btn small primary" onClick={() => seatAt(r.item!)}>Seat</button>
                </span>}
            </li>
          ))}
        </ul>}
    </section>
  );
}

function GuestCard({ guest, brief, table, cur, cc, outletName, onEdit, onBill }: { guest: Guest | null; brief: Brief | null; table: Table | null; cur: string; cc: string; outletName: string;
  onEdit: () => void; onBill: () => void }) {
  const brand = useBrandName();
  const points = useOutletScope().has("Regulars");
  if (!guest && !brief) return (
    <section className="o-card crm-guest-empty"><Empty icon="Users" title="No guest picked">Tap a seated table or a name in the queue to see their allergies{points ? ", likes and points" : " and likes"}.</Empty></section>
  );
  const name = guest?.name ?? brief!.name;
  const tier = guest?.tier ?? brief!.tier;
  const allergies = guest?.allergies ?? brief!.allergies;
  return (
    <section className="crm-guest" aria-label={`Guest ${name}`}>
      <div className="crm-guest-head">
        <span className="avatar">{initials(name)}</span>
        <div><b>{name}{(guest?.vip ?? brief?.vip) && <Icon name="Crown" size={15} />}</b><small>{table ? `${table.name} · party of ${table.covers}` : "In the queue"}</small></div>
        <span className={`crm-tier ${tierTone(tier)}`}>{tier}</span>
      </div>
      <div className="crm-guest-body">
        {guest && <div className="crm-stats">
          <div><span>Visits</span><b>{guest.visits}</b></div>
          <div><span>Spent here</span><b>{money(guest.spent, cur)}</b></div>
          {points && <div className="pts"><span>Points</span><b>{guest.points.toLocaleString("en-IN")}</b></div>}
        </div>}
        <p className="crm-label">Allergies</p>
        <div className="crm-tags">{allergies.length === 0 ? <span className="crm-tag ok">None noted</span> : allergies.map(a => <span key={a} className="crm-tag bad"><Icon name="TriangleAlert" size={12} />{a}</span>)}</div>
        {guest && <>
          <p className="crm-label">Usual dishes</p>
          <div className="crm-tags">{guest.favourites.length === 0 ? <span className="crm-tag">First order here</span> : guest.favourites.map(f => <span key={f.menuItemId} className="crm-tag fav"><Icon name="Star" size={12} />{f.name}</span>)}</div>
          {(guest.preferences || guest.note) && <div className="crm-notes">{guest.preferences && <p><b>Likes:</b> {guest.preferences}</p>}{guest.note && <p><b>Note:</b> {guest.note}</p>}</div>}
        </>}
        <div className="crm-guest-acts">
          {guest && <button type="button" className="o-btn small" onClick={onEdit}><Icon name="Pencil" size={15} />Edit profile</button>}
          {guest && <a className="o-btn small" href={wa(cc, guest.phone, `Namaste ${guest.name}! Thank you for dining with us at ${brand} ${outletName}.`)} target="_blank" rel="noreferrer"><Icon name="MessageCircle" size={15} />WhatsApp</a>}
          {table?.tabId && <button type="button" className="o-btn small primary" onClick={onBill}><Icon name="Banknote" size={15} />Take bill</button>}
        </div>
      </div>
    </section>
  );
}

function Catalog({ dishes, guard, favourites, onAdd, cur, target }: { dishes: Dish[] | null; guard: string[]; favourites: number[]; onAdd: (d: Dish, override?: boolean) => void; cur: string; target: Table | null }) {
  const [cat, setCat] = useState("All");
  const [q, setQ] = useState("");
  const [diet, setDiet] = useState<"" | "Vegetarian" | "Vegan">("");
  const [confirm, setConfirm] = useState<number | null>(null);
  const cats = useMemo(() => ["All", ...Array.from(new Set((dishes ?? []).map(d => d.category)))], [dishes]);
  if (!dishes) return <section className="o-card"><Loading what="Loading the menu" /></section>;
  const term = q.trim().toLowerCase();
  const list = dishes.filter(d => (cat === "All" || d.category === cat) && (!term || d.name.toLowerCase().includes(term))
    && (diet === "" || (diet === "Vegan" ? d.diet === "Vegan" : d.diet === "Vegan" || d.diet === "Vegetarian")))
    .sort((a, b) => Number(favourites.includes(b.id)) - Number(favourites.includes(a.id)) || Number(b.available) - Number(a.available));
  return (
    <section className="o-card" aria-labelledby="cat-h">
      <div className="o-card-head"><div><h2 id="cat-h">Menu</h2><p>{target?.tabId ? `Adding for ${target.name}` : "Allergy tags come from head office"}</p></div>
        {guard.length > 0 && <span className="crm-guard"><Icon name="ShieldCheck" size={15} />Guard: {guard.map(a => `${a}-free`).join(", ")}</span>}</div>
      <div className="crm-cat-tools">
        <label className="o-search-box"><Icon name="Search" size={16} /><input value={q} onChange={e => setQ(e.target.value)} placeholder="Find a dish" aria-label="Find a dish" /></label>
        <select value={diet} onChange={e => setDiet(e.target.value as typeof diet)} aria-label="Diet"><option value="">Any diet</option><option>Vegetarian</option><option>Vegan</option></select>
      </div>
      <div className="o-chips" role="tablist" aria-label="Category">
        {cats.map(c => <button key={c} type="button" role="tab" aria-selected={cat === c} onClick={() => setCat(c)}>{c}</button>)}
      </div>
      <div className="crm-dishes">
        {list.map(d => {
          const clash = (d.allergens ?? []).filter(a => guard.includes(a));
          return (
            <article key={d.id} className={`crm-dish${clash.length ? " clash" : ""}${d.available ? "" : " off"}`}>
              <div className="crm-dish-top"><b>{d.name}</b><span>{money2(d.price, cur)}</span></div>
              <div className="crm-tags small">
                {favourites.includes(d.id) && <span className="crm-tag fav"><Icon name="Star" size={11} />Usual</span>}
                {d.diet && <span className="crm-tag ok">{d.diet}</span>}
                {(d.spice ?? 0) > 0 && <span className="crm-tag spice">{"🌶".repeat(d.spice!)}</span>}
                {(d.allergens ?? []).map(a => <span key={a} className={`crm-tag${clash.includes(a) ? " bad" : ""}`}>{a}</span>)}
                {!d.allergens?.length && !d.diet && <span className="crm-tag mute">No tags yet</span>}
              </div>
              {clash.length > 0 && <p className="crm-clash"><Icon name="TriangleAlert" size={13} />Contains {clash.join(", ").toLowerCase()}</p>}
              <div className="crm-dish-act">
                {!d.available ? <small>Off today</small> : clash.length === 0 ? <button type="button" className="o-btn small dark" onClick={() => onAdd(d)}><Icon name="Plus" size={14} />Add</button>
                  : confirm === d.id ? <button type="button" className="o-btn small danger" onClick={() => { onAdd(d, true); setConfirm(null); }}>Guest agrees: add</button>
                  : <button type="button" className="o-btn small" onClick={() => setConfirm(d.id)}>Add with allergy override</button>}
              </div>
            </article>
          );
        })}
      </div>
    </section>
  );
}

function ConciergePanel({ outletId, customerId, tabId, dishes, onAdd, onNote }: { outletId: number; customerId: number | null; tabId: number | null; dishes: Dish[];
  onAdd: (d: Dish) => void; onNote: (t: string) => void }) {
  const [reply, setReply] = useState<Concierge | null>(null);
  const [ask, setAsk] = useState("");
  const [busy, setBusy] = useState(false);
  const [tick, setTick] = useState(0);
  const ai = useAssistant();
  const [more, setMore] = useState<{ text: string } | null>(null);
  const [waiting, setWaiting] = useState(false);
  const turn = useRef(0);
  useEffect(() => {
    let live = true;
    call<Concierge>(`/api/outlets/${outletId}/concierge`, { method: "POST", body: JSON.stringify({ customerId, tabId }) })
      .then(r => { if (live) setReply(r); }).catch(() => {});
    return () => { live = false; };
  }, [outletId, customerId, tabId, tick]);
  const send = async () => {
    if (!ask.trim()) return;
    const body = JSON.stringify({ customerId, tabId, question: ask });
    const mine = ++turn.current;
    setBusy(true); setMore(null); setWaiting(false);
    // The house rules answer at once. The AI adds to them when it's ready, and is left out if it can't.
    if (ai?.on) {
      setWaiting(true);
      call<{ text: string }>(`/api/outlets/${outletId}/assistant/guest`, { method: "POST", body })
        .then(a => { if (turn.current === mine) setMore(a); }).catch(() => {}).finally(() => { if (turn.current === mine) setWaiting(false); });
    }
    try { setReply(await call<Concierge>(`/api/outlets/${outletId}/concierge`, { method: "POST", body })); }
    catch { /* keep the last tips */ } finally { setBusy(false); }
  };
  const byId = (i: number) => dishes.find(d => d.id === i);
  return (
    <section className="crm-ai" aria-labelledby="ai-h">
      <div className="crm-ai-head"><h2 id="ai-h">Concierge</h2>
        <span>{ai?.on ? "House rules and AI" : "House rules"}</span>
        <button type="button" className="crm-ai-refresh" onClick={() => setTick(t => t + 1)} aria-label="Refresh tips"><Icon name="RefreshCw" size={15} /></button></div>
      {!reply ? <Loading what="Thinking" /> : reply.tips.length === 0 ? <p className="crm-hint">All calm. Pick a table to get tips for that guest.</p> :
        <div className="crm-tips">
          {reply.tips.map((t, i) => (
            <article key={i} className={`crm-tip k-${t.kind}`}>
              <span className="crm-tip-kind">{t.kind === "allergy" ? "Allergy safeguard" : t.kind === "pick" ? "Suggest" : t.kind === "pairing" ? "Pairing upsell"
                : t.kind === "wait" ? "Waiting guest" : t.kind === "kitchen" ? "Kitchen" : t.kind === "vip" ? "VIP" : t.kind === "points" ? "Loyalty" : "Moment"}</span>
              <b>{t.title}</b><p>{t.text}</p>
              {t.kind === "allergy" && <button type="button" className="crm-tip-btn" onClick={() => onNote(`ALLERGY: ${t.title.replace("Allergy guard: ", "")}. Clean board and tools.`)}>Add to chef note</button>}
              {(t.kind === "pick" || t.kind === "pairing") && t.dishIds.slice(0, 3).map(byId).filter((d): d is Dish => !!d).map(d =>
                <button key={d.id} type="button" className="crm-tip-btn" onClick={() => onAdd(d)}>Add {d.name}</button>)}
              {t.whatsApp && <a className="crm-tip-btn" href={t.whatsApp} target="_blank" rel="noreferrer"><Icon name="MessageCircle" size={14} />Send sorry on WhatsApp</a>}
            </article>
          ))}
        </div>}
      {reply?.answer && <div className="crm-answer"><Icon name="MessageCircle" size={15} /><p>{reply.answer}</p></div>}
      {waiting && <p className="crm-hint">The AI is thinking…</p>}
      {more && <div className="crm-answer"><Icon name="Sparkles" size={15} /><p>{more.text}</p></div>}
      <form className="crm-ask" onSubmit={e => { e.preventDefault(); send(); }}>
        <input value={ask} onChange={e => setAsk(e.target.value)} placeholder="Ask: what is gluten free? any vegan mains?" aria-label="Ask the concierge" />
        <button type="submit" disabled={busy || !ask.trim()} aria-label="Ask"><Icon name="Send" size={16} /></button>
      </form>
    </section>
  );
}

function Pipeline({ orders, cur, onAdvance }: { orders: PipeOrder[]; cur: string; onAdvance: (o: PipeOrder) => void }) {
  const [stage, setStage] = useState<"All" | (typeof STAGES)[number]>("All");
  const shown = orders.filter(o => stage === "All" || o.stage === stage);
  return (
    <section className="o-card" aria-labelledby="pipe-h">
      <div className="o-card-head"><h2 id="pipe-h">Order pipeline</h2><span className="crm-live"><span />Live</span></div>
      <div className="crm-stages">
        {STAGES.map(s => <div key={s} className={`crm-stage sg-${s}`}><b>{orders.filter(o => o.stage === s).length}</b><span>{s}</span></div>)}
      </div>
      <div className="o-chips" role="tablist" aria-label="Stage">
        {(["All", ...STAGES] as const).map(s => <button key={s} type="button" role="tab" aria-selected={stage === s} onClick={() => setStage(s)}>{s}</button>)}
      </div>
      {shown.length === 0 ? <p className="crm-hint">No orders here.</p> :
        <div className="crm-pipe">
          {shown.slice().reverse().map(o => (
            <article key={o.id} className={`crm-order sg-${o.stage}`}>
              <div className="crm-order-top"><b>#{o.number}</b>{o.tableName ? <span className="crm-q-table">{o.tableName}</span> : <span className="crm-q-table mute">{o.channel ?? (o.type === "DineIn" ? "Dine in" : o.type)}</span>}
                <span className="crm-order-guest">{o.guest ?? ""}</span><small className={o.minutes > 14 && o.stage !== "Served" ? "late" : ""}>{o.minutes}m</small></div>
              <span className={`crm-stage-pill sg-${o.stage}`}>{o.stage === "Firing" ? "Firing in kitchen" : o.stage === "Plated" ? "Plated / pass" : o.stage}</span>
              <p>{o.items}</p>
              {o.note && <p className={`crm-order-note${/allerg/i.test(o.note) ? " alg" : ""}`}><Icon name={/allerg/i.test(o.note) ? "TriangleAlert" : "ScrollText"} size={13} />{o.note}</p>}
              <div className="crm-order-foot"><b>{money2(o.total, cur)}</b>
                {NEXT[o.stage] && <button type="button" className="o-btn small dark" onClick={() => onAdvance(o)}>{NEXT[o.stage]}<Icon name="ChevronRight" size={14} /></button>}</div>
            </article>
          ))}
        </div>}
    </section>
  );
}

function GuestFinder({ outletId, onPick }: { outletId: number; onPick: (g: { id: number; name: string } | null, phone: string, name: string) => void }) {
  const [phone, setPhone] = useState("");
  const [name, setName] = useState("");
  const [found, setFound] = useState<{ guest: Brief; phone: string; visits: number }[]>([]);
  useEffect(() => {
    const t = phone.replace(/\D/g, "");
    if (t.length < 4) return;
    let live = true;
    const h = setTimeout(() => call<typeof found>(`/api/outlets/${outletId}/guests?q=${t}`).then(r => { if (live) setFound(r); }).catch(() => {}), 250);
    return () => { live = false; clearTimeout(h); };
  }, [phone, outletId]);
  const list = phone.replace(/\D/g, "").length < 4 ? [] : found;
  return (
    <div className="crm-finder">
      <label className="crm-field"><span>Mobile number (finds members)</span><input inputMode="tel" value={phone} onChange={e => { setPhone(e.target.value); onPick(null, e.target.value, name); }} placeholder="98XXXXXXXX" /></label>
      {list.length > 0 && <ul className="crm-found">{list.map(f => <li key={f.guest.id}><button type="button" onClick={() => { setPhone(f.phone); setName(f.guest.name); setFound([]); onPick({ id: f.guest.id!, name: f.guest.name }, f.phone, f.guest.name); }}>
        <b>{f.guest.name}</b><small>{f.phone} · {f.guest.tier} · {f.visits} visits{f.guest.allergies.length ? ` · ${f.guest.allergies.join(", ")}` : ""}</small></button></li>)}</ul>}
      <label className="crm-field"><span>Name</span><input value={name} onChange={e => { setName(e.target.value); onPick(null, phone, e.target.value); }} placeholder="Guest name" /></label>
    </div>
  );
}

/** Seats guests at a free table, linked to their member profile when they give a number. */
function SeatSheet({ table, outletId, cc, onClose, onDone }: { table: Table; outletId: number; cc: string; onClose: () => void; onDone: (tableId: number) => void }) {
  const [covers, setCovers] = useState(Math.min(2, table.seats));
  const [who, setWho] = useState<{ id: number | null; phone: string; name: string }>({ id: null, phone: "", name: "" });
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  void cc;
  const go = async () => {
    setBusy(true); setErr(null);
    try {
      let customerId = who.id;
      if (!customerId && who.phone.replace(/\D/g, "").length >= 10)
        customerId = (await call<Guest>(`/api/outlets/${outletId}/guests`, { method: "POST", body: JSON.stringify({ phone: who.phone, name: who.name || null }) })).id;
      await call(`/api/outlets/${outletId}/tables/${table.id}/tabs`, { method: "POST", body: JSON.stringify({ covers, customerId, guestName: customerId ? null : who.name || null }) });
      onDone(table.id);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); setBusy(false); }
  };
  return (
    <Sheet title={`Seat guests at ${table.name}`} onClose={onClose}>
      <label className="crm-field"><span>Guests</span>
        <span className="o-qty big"><button type="button" aria-label="One fewer" onClick={() => setCovers(c => Math.max(1, c - 1))}><Icon name="Minus" size={16} /></button><b>{covers}</b>
          <button type="button" aria-label="One more" onClick={() => setCovers(c => c + 1)}><Icon name="Plus" size={16} /></button></span></label>
      <GuestFinder outletId={outletId} onPick={(g, phone, name) => setWho({ id: g?.id ?? null, phone, name })} />
      <p className="crm-hint">A new number is saved as a customer, so their allergies and likes are kept for next time.</p>
      {err && <p className="o-error" role="alert">{err}</p>}
      <button type="button" className="o-btn primary big" disabled={busy} onClick={go}><Icon name="Armchair" size={18} />Seat {covers}</button>
    </Sheet>
  );
}

/** A party at the door: seat them now at the best free table, or put them on the waitlist. */
function WalkInSheet({ board, outletId, onClose, onDone }: { board: Board; outletId: number; onClose: () => void; onDone: (msg: string) => void }) {
  const [party, setParty] = useState(2);
  const [who, setWho] = useState<{ id: number | null; phone: string; name: string }>({ id: null, phone: "", name: "" });
  const [err, setErr] = useState<string | null>(null);
  const free = board.tables.filter(t => t.state === "Free" && t.seats >= party).sort((a, b) => a.seats - b.seats);
  const [tableId, setTableId] = useState<number | "">("");
  const best = tableId === "" ? free[0] : free.find(t => t.id === tableId);
  const seat = async () => {
    if (!best) return;
    try {
      let customerId = who.id;
      if (!customerId && who.phone.replace(/\D/g, "").length >= 10)
        customerId = (await call<Guest>(`/api/outlets/${outletId}/guests`, { method: "POST", body: JSON.stringify({ phone: who.phone, name: who.name || null }) })).id;
      await call(`/api/outlets/${outletId}/tables/${best.id}/tabs`, { method: "POST", body: JSON.stringify({ covers: party, customerId, guestName: customerId ? null : who.name || null }) });
      onDone(`Seated ${who.name || "walk-in"} at ${best.name}`);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); }
  };
  const wait = async () => {
    if (!who.name.trim()) { setErr("Add a name for the waitlist."); return; }
    try {
      await call(`/api/outlets/${outletId}/waitlist`, { method: "POST", body: JSON.stringify({ name: who.name, phone: who.phone || null, partySize: party }) });
      onDone(`${who.name} added to the waitlist`);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); }
  };
  return (
    <Sheet title="Walk-in" onClose={onClose}>
      <label className="crm-field"><span>Party size</span>
        <span className="o-qty big"><button type="button" aria-label="One fewer" onClick={() => setParty(c => Math.max(1, c - 1))}><Icon name="Minus" size={16} /></button><b>{party}</b>
          <button type="button" aria-label="One more" onClick={() => setParty(c => c + 1)}><Icon name="Plus" size={16} /></button></span></label>
      <GuestFinder outletId={outletId} onPick={(g, phone, name) => setWho({ id: g?.id ?? null, phone, name })} />
      {free.length > 0 ? <label className="crm-field"><span>Table</span>
        <select value={tableId} onChange={e => setTableId(e.target.value ? Number(e.target.value) : "")}>
          <option value="">Best fit: {free[0].name} ({free[0].seats} seats, {free[0].area})</option>
          {free.map(t => <option key={t.id} value={t.id}>{t.name} · {t.seats} seats · {t.area}</option>)}</select></label>
        : <p className="crm-hint">No free table for {party}. Average table turn is about {board.kpis.avgTurnMinutes} minutes.</p>}
      {err && <p className="o-error" role="alert">{err}</p>}
      <div className="crm-sheet-acts">
        <button type="button" className="o-btn" onClick={wait}><Icon name="Clock" size={17} />Add to waitlist</button>
        <button type="button" className="o-btn primary" disabled={!best} onClick={seat}><Icon name="Armchair" size={17} />Seat now</button>
      </div>
    </Sheet>
  );
}

function EditGuest({ guest, outletId, onClose, onSaved }: { guest: Guest; outletId: number; onClose: () => void; onSaved: (g: Guest) => void }) {
  const [form, setForm] = useState({ name: guest.name, allergies: guest.allergies, preferences: guest.preferences ?? "", vip: guest.vip, note: guest.note ?? "" });
  const [err, setErr] = useState<string | null>(null);
  const flip = (a: string) => setForm(f => ({ ...f, allergies: f.allergies.includes(a) ? f.allergies.filter(x => x !== a) : [...f.allergies, a] }));
  const save = () => call<Guest>(`/api/outlets/${outletId}/guests/${guest.id}`, { method: "PUT", body: JSON.stringify(form) }).then(onSaved)
    .catch(e => setErr(e instanceof Error ? e.message : String(e)));
  return (
    <Sheet title={`Guest profile: ${guest.name}`} onClose={onClose}>
      <label className="crm-field"><span>Name</span><input value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} /></label>
      <p className="crm-label">Allergies (the kitchen and the menu guard use these)</p>
      <div className="crm-allergy-pick">{ALLERGENS.map(a => <button key={a} type="button" aria-pressed={form.allergies.includes(a)} onClick={() => flip(a)}>{a}</button>)}</div>
      <label className="crm-field"><span>Likes and diet</span><input value={form.preferences} maxLength={200} onChange={e => setForm({ ...form, preferences: e.target.value })} placeholder="Vegetarian, likes it spicy, window seat" /></label>
      <label className="crm-field"><span>Note for staff</span><textarea rows={2} maxLength={300} value={form.note} onChange={e => setForm({ ...form, note: e.target.value })} placeholder="Birthday in March, prefers green tea" /></label>
      <label className="o-check"><input type="checkbox" checked={form.vip} onChange={e => setForm({ ...form, vip: e.target.checked })} />VIP guest (manager says hello)</label>
      {err && <p className="o-error" role="alert">{err}</p>}
      <button type="button" className="o-btn primary big" onClick={save}>Save profile</button>
    </Sheet>
  );
}

/** Takes the whole table's bill by cash, card, QR or khata, crediting the guest's points and using them if they want. */
function BillSheet({ table, guest, outletId, cur, onClose, onDone }: { table: Table; guest: Guest | null; outletId: number; cur: string; onClose: () => void; onDone: () => void }) {
  const points = useOutletScope().has("Regulars");
  const tab = useLoad<{ remainingTotal: number }>(`/api/outlets/${outletId}/tabs/${table.tabId}`);
  const [how, setHow] = useState<Pay>(CASH);
  const [redeem, setRedeem] = useState(false);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const pay = async () => {
    setBusy(true); setErr(null);
    try {
      await call(`/api/outlets/${outletId}/tabs/${table.tabId}/bills`, { method: "POST", body: JSON.stringify({ bills: [{ ...payBody(how),
        customerPhone: guest?.phone ?? null, customerName: guest?.name ?? null, redeemPoints: redeem && guest ? guest.points : 0 }] }) });
      await call(`/api/outlets/${outletId}/tabs/${table.tabId}/close`, { method: "POST", body: JSON.stringify({ force: false }) }).catch(() => {});
      onDone();
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); setBusy(false); }
  };
  return (
    <Sheet title={`Bill for ${table.name}`} onClose={onClose}>
      <div className="crm-bill-total"><span>To pay</span><b>{tab.data ? money2(tab.data.remainingTotal, cur) : "…"}</b></div>
      <PayMethod outletId={outletId} total={tab.data?.remainingTotal ?? 0} cur={cur} value={how} onChange={setHow} />
      {points && (guest ? <>
        <p className="crm-hint">{guest.name} earns points on this bill.</p>
        {guest.canRedeem && <label className="o-check"><input type="checkbox" checked={redeem} onChange={e => setRedeem(e.target.checked)} />
          Use {guest.points.toLocaleString("en-IN")} points (worth {money2(guest.pointsValue, cur)})</label>}
      </> : <p className="crm-hint">No member on this table, so no points are earned.</p>)}
      {err && <p className="o-error" role="alert">{err}</p>}
      <button type="button" className="o-btn primary big" disabled={busy || !tab.data || !payReady(how)} onClick={pay}><Icon name="Banknote" size={18} />{busy ? "Taking payment…" : payWords(how)}</button>
    </Sheet>
  );
}
