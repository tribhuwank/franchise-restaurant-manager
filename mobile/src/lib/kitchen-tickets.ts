import type { Order, OrderStatus, OrderType } from './api';

/**
 * Tickets that reach the kitchen tablet straight from a till over the outlet's Wi-Fi, while the internet is down,
 * and the steps cooks take while offline. Pure functions: the screen and the network code live elsewhere.
 */
export type LocalTicket = {
  clientOrderId: string; outletId: number; code: string; type: OrderType; label: string | null;
  lines: { name: string; quantity: number }[]; placedAt: string; receivedAt?: string;
};
export type Step = 'Preparing' | 'Ready' | 'Served';
/** A cook's tap, kept until the server has it. orderId for orders the server already knows; clientOrderId for local tickets. */
export type KitchenAction = { orderId?: number; clientOrderId?: string; status: Step; at: string };
export type Card = {
  key: string; status: OrderStatus; createdAt: string; local: boolean;
  orderId?: number; clientOrderId?: string; order?: Order; ticket?: LocalTicket; pending: boolean;
};

export const PORT = 8899;
const FLOW: OrderStatus[] = ['New', 'Preparing', 'Ready', 'Served'];
const MAX_AGE_MS = 12 * 3600_000;
const MAX_LINE = 16_000;

export const nextStep = (s: OrderStatus): Step | null => (s === 'New' ? 'Preparing' : s === 'Preparing' ? 'Ready' : s === 'Ready' ? 'Served' : null);
const rank = (s: OrderStatus) => FLOW.indexOf(s);

/** One line for the wire: the ticket and its signature with the outlet's kitchen key. */
export function signTicket(t: LocalTicket, key: string): string {
  const body = JSON.stringify(t);
  return JSON.stringify({ t: body, m: hex(hmacSha256(fromBase64(key), utf8(body))) }) + '\n';
}

/** Checks a line from a till. Refuses anything unsigned, for another outlet, too old, or not shaped like a ticket. */
export function readTicket(line: string, key: string, outletId: number, now = Date.now()): { ticket: LocalTicket } | { error: string } {
  if (line.length > MAX_LINE) return { error: 'too long' };
  let msg: { t?: unknown; m?: unknown };
  try { msg = JSON.parse(line); } catch { return { error: 'not a ticket' }; }
  if (typeof msg.t !== 'string' || typeof msg.m !== 'string') return { error: 'not a ticket' };
  if (!sameHex(hex(hmacSha256(fromBase64(key), utf8(msg.t))), msg.m)) return { error: 'wrong key' };
  let t: LocalTicket;
  try { t = JSON.parse(msg.t); } catch { return { error: 'not a ticket' }; }
  const ok = t && typeof t.clientOrderId === 'string' && /^[0-9a-f-]{36}$/i.test(t.clientOrderId) && t.outletId === outletId
    && Array.isArray(t.lines) && t.lines.length > 0 && t.lines.length <= 100
    && t.lines.every(l => typeof l.name === 'string' && l.name.length <= 120 && Number.isInteger(l.quantity) && l.quantity > 0 && l.quantity <= 999)
    && ['DineIn', 'Takeaway', 'Delivery'].includes(t.type) && typeof t.placedAt === 'string';
  if (!ok) return { error: t?.outletId !== outletId ? 'another outlet' : 'not a ticket' };
  const age = now - Date.parse(t.placedAt);
  if (!(age < MAX_AGE_MS) || age < -10 * 60_000) return { error: 'too old' };
  return { ticket: { clientOrderId: t.clientOrderId.toLowerCase(), outletId: t.outletId, code: String(t.code ?? '').slice(0, 8), type: t.type,
    label: typeof t.label === 'string' ? t.label.slice(0, 60) : null, lines: t.lines.map(l => ({ name: l.name, quantity: l.quantity })), placedAt: t.placedAt } };
}

/** Adds a cook's tap, replacing an earlier tap for the same order. */
export function addAction(list: KitchenAction[], a: KitchenAction): KitchenAction[] {
  const same = (x: KitchenAction) => (a.orderId != null && x.orderId === a.orderId) || (a.clientOrderId != null && x.clientOrderId === a.clientOrderId);
  return [...list.filter(x => !same(x)), a];
}

/** Takes back a tap the server doesn't have yet: one step back, or the tap goes when the ticket is where the server has it. */
export function undoAction(list: KitchenAction[], card: Card, at: string): KitchenAction[] {
  const back = FLOW[rank(card.status) - 1];
  const sent = card.order?.status ?? 'New';
  const ids = { orderId: card.orderId, clientOrderId: card.clientOrderId };
  const rest = addAction(list, { ...ids, status: 'Preparing', at }).slice(0, -1);
  return rank(back) > rank(sent) ? [...rest, { ...(card.orderId != null ? { orderId: card.orderId } : { clientOrderId: card.clientOrderId }), status: back as Step, at }] : rest;
}

/** Drops local tickets the server now has and ones too old to matter. */
export function keepTickets(tickets: LocalTicket[], orders: Order[], now = Date.now()): LocalTicket[] {
  const known = new Set(orders.map(o => o.clientOrderId?.toLowerCase()).filter(Boolean));
  return tickets.filter(t => !known.has(t.clientOrderId) && now - Date.parse(t.placedAt) < MAX_AGE_MS);
}

/** What the kitchen shows: the server's open orders and the local tickets, each moved on by any taps not yet sent. Served ones drop off. */
export function cards(orders: Order[], tickets: LocalTicket[], actions: KitchenAction[]): Card[] {
  const out: Card[] = [];
  const known = new Set<string>();
  const tapFor = (orderId?: number, clientOrderId?: string | null) =>
    actions.find(a => (orderId != null && a.orderId === orderId) || (clientOrderId && a.clientOrderId === clientOrderId.toLowerCase()));
  for (const o of orders) {
    if (rank(o.status) < 0) continue;
    if (o.clientOrderId) known.add(o.clientOrderId.toLowerCase());
    const tap = tapFor(o.id, o.clientOrderId);
    const status = tap && rank(tap.status) > rank(o.status) ? tap.status : o.status;
    if (status === 'Served') continue;
    out.push({ key: `o${o.id}`, status, createdAt: o.createdAt, local: false, orderId: o.id, clientOrderId: o.clientOrderId ?? undefined, order: o, pending: status !== o.status });
  }
  for (const t of tickets) {
    if (known.has(t.clientOrderId)) continue;
    const tap = tapFor(undefined, t.clientOrderId);
    const status: OrderStatus = tap?.status ?? 'New';
    if (status === 'Served') continue;
    out.push({ key: `t${t.clientOrderId}`, status, createdAt: t.placedAt, local: true, clientOrderId: t.clientOrderId, ticket: t, pending: true });
  }
  return out.sort((a, b) => a.createdAt.localeCompare(b.createdAt));
}

/**
 * SHA-256 and HMAC-SHA256 (kept in this file so node's test runner can load it without a bundler) in plain TypeScript, so a till and the kitchen tablet can sign and check local tickets
 * without a native module and without the internet.
 */
const K = new Uint32Array([
  0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3,
  0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
  0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967, 0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13,
  0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
  0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3, 0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208,
  0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
]);

export function sha256(data: Uint8Array): Uint8Array {
  const h = new Uint32Array([0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19]);
  const len = data.length;
  const total = Math.ceil((len + 9) / 64) * 64;
  const buf = new Uint8Array(total);
  buf.set(data);
  buf[len] = 0x80;
  const view = new DataView(buf.buffer);
  view.setUint32(total - 8, Math.floor((len * 8) / 0x100000000));
  view.setUint32(total - 4, (len * 8) >>> 0);
  const w = new Uint32Array(64);
  const rot = (x: number, n: number) => (x >>> n) | (x << (32 - n));
  for (let off = 0; off < total; off += 64) {
    for (let i = 0; i < 16; i++) w[i] = view.getUint32(off + i * 4);
    for (let i = 16; i < 64; i++) {
      const s0 = rot(w[i - 15], 7) ^ rot(w[i - 15], 18) ^ (w[i - 15] >>> 3);
      const s1 = rot(w[i - 2], 17) ^ rot(w[i - 2], 19) ^ (w[i - 2] >>> 10);
      w[i] = (w[i - 16] + s0 + w[i - 7] + s1) >>> 0;
    }
    let [a, b, c, d, e, f, g, hh] = h;
    for (let i = 0; i < 64; i++) {
      const t1 = (hh + (rot(e, 6) ^ rot(e, 11) ^ rot(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) >>> 0;
      const t2 = ((rot(a, 2) ^ rot(a, 13) ^ rot(a, 22)) + ((a & b) ^ (a & c) ^ (b & c))) >>> 0;
      hh = g; g = f; f = e; e = (d + t1) >>> 0; d = c; c = b; b = a; a = (t1 + t2) >>> 0;
    }
    h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
  }
  const out = new Uint8Array(32);
  const ov = new DataView(out.buffer);
  for (let i = 0; i < 8; i++) ov.setUint32(i * 4, h[i]);
  return out;
}

export const utf8 = (s: string) => new TextEncoder().encode(s);
export const hex = (b: Uint8Array) => Array.from(b, x => x.toString(16).padStart(2, '0')).join('');

export function fromBase64(s: string): Uint8Array {
  const abc = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
  const clean = s.replace(/[^A-Za-z0-9+/]/g, '');
  const out: number[] = [];
  let bits = 0, acc = 0;
  for (const ch of clean) {
    acc = (acc << 6) | abc.indexOf(ch);
    bits += 6;
    if (bits >= 8) { bits -= 8; out.push((acc >> bits) & 0xff); }
  }
  return new Uint8Array(out);
}

export function hmacSha256(key: Uint8Array, message: Uint8Array): Uint8Array {
  let k = key.length > 64 ? sha256(key) : key;
  const block = new Uint8Array(64);
  block.set(k);
  k = block;
  const inner = new Uint8Array(64 + message.length);
  const outer = new Uint8Array(64 + 32);
  for (let i = 0; i < 64; i++) { inner[i] = k[i] ^ 0x36; outer[i] = k[i] ^ 0x5c; }
  inner.set(message, 64);
  outer.set(sha256(inner), 64);
  return sha256(outer);
}

/** Compares without stopping at the first difference. */
export function sameHex(a: string, b: string) {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}
