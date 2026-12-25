export type Spot = { latitude: number; longitude: number };

function meters(a: Spot, b: Spot) {
  const rad = (d: number) => (d * Math.PI) / 180;
  const h = Math.sin(rad(b.latitude - a.latitude) / 2) ** 2 + Math.cos(rad(a.latitude)) * Math.cos(rad(b.latitude)) * Math.sin(rad(b.longitude - a.longitude) / 2) ** 2;
  return Math.round(2 * 6_371_000 * Math.asin(Math.sqrt(h)));
}

/** What to tell a rider who must give a reason to mark this delivered from here, or null at the customer's address. The server checks it again. */
export function awayFrom(job: { latitude: number | null; longitude: number | null; deliverWithin?: number }, here: Spot | null): string | null {
  if (!job.deliverWithin) return null;
  if (job.latitude === null || job.longitude === null) return "This order has no place on the map.";
  if (!here) return "This device didn't give its position. Allow location for this site and try again.";
  const m = meters(here, { latitude: job.latitude, longitude: job.longitude });
  return m > job.deliverWithin ? `You are ${m < 1000 ? `${m} m` : `${(m / 1000).toFixed(1)} km`} from the customer.` : null;
}

/** Where this device is now, or null when it can't or may not say within ten seconds. */
export const whereAmI = () => new Promise<Spot | null>(done => {
  if (!navigator.geolocation) return done(null);
  navigator.geolocation.getCurrentPosition(p => done({ latitude: p.coords.latitude, longitude: p.coords.longitude }), () => done(null),
    { enableHighAccuracy: true, timeout: 10_000, maximumAge: 5_000 });
});
