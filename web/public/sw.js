// Nepali Grains order alerts (standard Web Push). Shows the notification the server sends and opens the tracking page when tapped.
self.addEventListener("push", event => {
  let data = { title: "Nepali Grains", body: "", url: "/" };
  try { data = { ...data, ...event.data.json() }; } catch { /* plain text */ }
  event.waitUntil(self.registration.showNotification(data.title, { body: data.body, icon: "/icon.png", badge: "/icon.png", data: { url: data.url } }));
});
self.addEventListener("notificationclick", event => {
  event.notification.close();
  const url = event.notification.data?.url || "/";
  event.waitUntil(self.clients.matchAll({ type: "window" }).then(list => {
    for (const c of list) if (c.url === url && "focus" in c) return c.focus();
    return self.clients.openWindow(url);
  }));
});
