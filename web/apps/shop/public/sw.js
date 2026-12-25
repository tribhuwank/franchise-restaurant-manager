// The ordering website's worker. It does two things:
// 1. Order alerts (standard Web Push): shows the notification the server sends and opens the tracking page when tapped.
// 2. With no internet, shows /offline.html instead of the browser's error page.
// It never keeps menus, prices, open or closed restaurants, or orders: those always come from the server.
const CACHE = "ng-offline-v1";
const OFFLINE = "/offline.html";
// Head office, the outlet site and the hotel desk share this address. Only the customer pages below are touched (a test checks the list).
const PAGES = ["about", "account", "book", "booking", "breakdown", "catering", "gift", "gifts", "help", "hotel", "order", "own-a-franchise", "privacy", "rtc", "stop", "t", "terms", "track", "wait"];

self.addEventListener("install", event => {
  self.skipWaiting();
  event.waitUntil(caches.open(CACHE).then(c => c.add(new Request(OFFLINE, { cache: "reload" }))));
});
self.addEventListener("activate", event => {
  event.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith("ng-offline-") && k !== CACHE).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});
self.addEventListener("fetch", event => {
  if (event.request.mode !== "navigate" || !PAGES.includes(new URL(event.request.url).pathname.split("/")[1])) return;
  event.respondWith(fetch(event.request).catch(async e => {
    const page = await caches.match(OFFLINE);
    if (page) return page;
    throw e;
  }));
});

self.addEventListener("push", event => {
  let data = { title: "Nepali Grains", body: "", url: "/order" };
  try { data = { ...data, ...event.data.json() }; } catch { /* plain text */ }
  event.waitUntil(self.registration.showNotification(data.title, { body: data.body, icon: "/app-icon/192", badge: "/app-icon/192", data: { url: data.url } }));
});
self.addEventListener("notificationclick", event => {
  event.notification.close();
  const url = event.notification.data?.url || "/order";
  event.waitUntil(self.clients.matchAll({ type: "window" }).then(list => {
    for (const c of list) if (c.url === url && "focus" in c) return c.focus();
    return self.clients.openWindow(url);
  }));
});
