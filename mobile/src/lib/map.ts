// Small map maths for the rider's delivery screen: OpenStreetMap tiles are 256 px squares in the Web Mercator projection.
export type Point = { lat: number; lng: number };
export type View = { center: Point; zoom: number };
export const TILE = 256;
export const MIN_ZOOM = 3;
export const MAX_ZOOM = 19;

/** A point's place on the whole-world picture at a zoom level, in pixels. */
export function toPixels(p: Point, zoom: number) {
  const size = TILE * 2 ** zoom;
  const s = Math.sin((Math.max(-85, Math.min(85, p.lat)) * Math.PI) / 180);
  return { x: ((p.lng + 180) / 360) * size, y: (0.5 - Math.log((1 + s) / (1 - s)) / (4 * Math.PI)) * size };
}

export function toPoint(x: number, y: number, zoom: number): Point {
  const size = TILE * 2 ** zoom;
  return { lat: (Math.atan(Math.sinh(Math.PI * (1 - (2 * y) / size))) * 180) / Math.PI, lng: (x / size) * 360 - 180 };
}

/** The closest view that shows every point, with room for the pins at the edges. */
export function fit(points: Point[], width: number, height: number, padding = 40): View | null {
  if (points.length === 0) return null;
  const lats = points.map(p => p.lat), lngs = points.map(p => p.lng);
  const a = { lat: Math.max(...lats), lng: Math.min(...lngs) }, b = { lat: Math.min(...lats), lng: Math.max(...lngs) };
  let zoom = 16;
  for (; zoom > MIN_ZOOM; zoom--) {
    const p = toPixels(a, zoom), q = toPixels(b, zoom);
    if (q.x - p.x <= width - 2 * padding && q.y - p.y <= height - 2 * padding) break;
  }
  const p = toPixels(a, zoom), q = toPixels(b, zoom);
  return { center: toPoint((p.x + q.x) / 2, (p.y + q.y) / 2, zoom), zoom };
}

/** The tiles that cover a view, and where each goes on the screen. */
export function tilesFor(view: View, width: number, height: number) {
  const c = toPixels(view.center, view.zoom), left = c.x - width / 2, top = c.y - height / 2, n = 2 ** view.zoom;
  const out: { key: string; x: number; y: number; z: number; left: number; top: number }[] = [];
  for (let y = Math.max(0, Math.floor(top / TILE)); y <= Math.min(n - 1, Math.floor((top + height) / TILE)); y++)
    for (let i = Math.floor(left / TILE); i <= Math.floor((left + width) / TILE); i++) {
      const x = ((i % n) + n) % n;
      out.push({ key: `${view.zoom}/${i}/${y}`, x, y, z: view.zoom, left: Math.round(i * TILE - left), top: Math.round(y * TILE - top) });
    }
  return out;
}

function straightKm(a: Point, b: Point) {
  const rad = (d: number) => (d * Math.PI) / 180;
  const h = Math.sin(rad(b.lat - a.lat) / 2) ** 2 + Math.cos(rad(a.lat)) * Math.cos(rad(b.lat)) * Math.sin(rad(b.lng - a.lng) / 2) ** 2;
  return 2 * 6371 * Math.asin(Math.sqrt(h));
}

/** Roughly the distance by road: the straight line times 1.4, as the server works out rider pay. */
export const roadKm = (a: Point, b: Point) => straightKm(a, b) * 1.4;

export type Away = { why: 'far'; meters: number } | { why: 'pin' } | { why: 'position' };

/** Why the rider must give a reason to mark this delivered from here, or null at the customer's address. The server checks it again. */
export function awayFrom(job: { latitude: number | null; longitude: number | null; deliverWithin?: number }, here: Point | null): Away | null {
  if (!job.deliverWithin) return null;
  if (job.latitude === null || job.longitude === null) return { why: 'pin' };
  if (!here) return { why: 'position' };
  const meters = Math.round(straightKm(here, { lat: job.latitude, lng: job.longitude }) * 1000);
  return meters > job.deliverWithin ? { why: 'far', meters } : null;
}

/** Turn-by-turn directions in the phone's map app, free and without a key. Without a pin it looks up the written address. */
export function directionsUrl(d: { latitude: number | null; longitude: number | null; address: string }, city: string) {
  const to = d.latitude !== null && d.longitude !== null ? `${d.latitude},${d.longitude}`
    : d.address.toLowerCase().includes(city.toLowerCase()) ? d.address : `${d.address}, ${city}`;
  return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(to)}&travelmode=two-wheeler&dir_action=navigate`;
}
