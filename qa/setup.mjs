// Fills the new database with one of everything, so that no page is tested empty: a hotel, bookings, orders in every state, a complaint and so on.
import { existsSync, writeFileSync } from "node:fs";
import { as, sql } from "./lib.mjs";

const day = n => new Date(Date.now() + n * 86_400_000).toISOString().slice(0, 10);

const FILE = new URL(".data.json", import.meta.url);

export default async function setup() {
  if (existsSync(FILE)) return; // the app has been running since the last test run (serve.mjs removes the file when it starts)
  const [guest, manager, cashier, cook, rider, hq] = [null, "thamel.manager", "thamel.cashier", "thamel.cook", "thamel.rider", "hq"].map(as);
  const outlets = await hq.get("/api/outlets"), thamel = outlets.find(o => o.name === "Thamel").id, delhi = outlets.find(o => o.name === "Connaught Place").id;
  const at = `/api/outlets/${thamel}`, shop = `/api/shop/outlets/${thamel}`;
  sql(`UPDATE platform."Outlets" SET "LegalName" = 'Test Foods Pvt Ltd', "Address" = 'Test Road 1', "Phone" = '014000000', "TaxRegistration" = CASE "CountryCode" WHEN 'NP' THEN '600000001' ELSE '07ABCDE1234F1Z5' END`);
  const menu = (await guest.get(shop)).menu, dish = menu.find(m => m.name.includes("pizza")).id;
  const lines = [{ menuItemId: dish, quantity: 2 }];
  const order = (type, more) => guest.post(`${shop}/orders`, { type, lines, name: "Asha Rai", phone: "9841234567", paymentMethod: "Cash", ...more });
  const here = { latitude: 27.7154, longitude: 85.3123 };

  await cashier.post(`${at}/till/open`, { openingFloat: 5000 });
  const zone = (await guest.get(shop)).zones[0].id;
  const pickup = await order("Pickup"), delivery = await order("Delivery", { zoneId: zone, address: "House 12, Thamel Marg", ...here });
  const cancelled = await order("Pickup");
  await guest.post(`/api/shop/track/${cancelled.code}/cancel`, {});
  await cashier.post(`${at}/orders`, { type: "Takeaway", paymentMethod: "Cash", lines });

  const tables = await cashier.get(`${at}/tables`);
  await cashier.post(`${at}/tables/${tables[0].id}/tabs`, { covers: 2 });
  await manager.put(`${at}/booking-settings`, { bookings: true, hours: "10:00-21:00", maxParty: 10 });
  const slot = (await guest.get(`${shop}/booking-slots?date=${day(2)}&size=2`)).slots.find(s => s.free);
  const booking = await guest.post(`${shop}/bookings`, { name: "Asha Rai", phone: "9841234567", partySize: 2, at: slot.at });
  await cashier.post(`${at}/waitlist`, { name: "Mina", phone: "9841000007", partySize: 2 });
  const complaint = await guest.post("/api/shop/complaints", { outletId: thamel, name: "Asha Rai", phone: "9841234567", category: "Food quality", details: "The pizza was cold when it came." });
  const catering = await guest.post("/api/shop/catering", { outletId: thamel, name: "Asha Rai", phone: "9841234567", eventDate: day(10), eventTime: "13:00", guests: 40, delivery: false, lines: [{ menuItemId: dish, quantity: 40 }] });
  const gift = await cashier.post(`${at}/gift-cards`, { amount: 1000, paymentMethod: "Cash", buyerName: "Asha", recipientName: "Mina" });
  const bought = await guest.post("/api/shop/gift-cards/buy", { outletId: thamel, amount: 1500, paymentMethod: "eSewa", buyerName: "Asha", buyerPhone: "9841234567" });
  const pack = await hq.post("/api/ready-to-cook", { name: "Test khichdi kit", netQuantity: "500 g", description: "Rice and lentils", ingredientsText: "Rice, moong dal", veg: true, storage: "Dry place", cookingSteps: "Boil it.", cookMinutes: 20, serves: 4, priceNP: 450, active: true });
  await manager.post(`${at}/equipment/starter`, {});
  const sticker = (await manager.post(`${at}/equipment/qr-all`, {}))[0].token;
  await guest.post("/api/shop/franchise-enquiry", { name: "Hari Rai", phone: "9841234568", countryCode: "NP", city: "Pokhara" });

  const hotel = `${at}/hotel`;
  await manager.put(`${hotel}/settings`, { on: true, checkIn: "14:00", checkOut: "12:00", consent: true });
  const type = await manager.post(`${hotel}/types`, { name: "Deluxe", sleeps: 2, rate: 2260 });
  for (const name of ["101", "102", "103"]) await manager.post(`${hotel}/rooms`, { name, typeId: type.id });
  await manager.post(`${hotel}/services`, { kind: "Wellness", name: "Massage", price: 1130, per: "Person", minutes: 60, online: true, times: ["10:00", "15:00"] });
  await manager.put(`${hotel}/online`, { on: true, terms: "Free until the day before." });
  const room = await guest.post(`/api/shop/hotels/${thamel}/bookings`, { name: "Anna Berg", phone: "+44 7700 900123", people: 2, typeId: type.id, arrive: day(3), depart: day(5), acceptTerms: true });

  const qr = (await manager.get(`${at}/table-qr`)).tables.find(t => t.tableId === tables[0].id || t.id === tables[0].id).url.split("/").at(-1);
  const lists = await hq.get(`${at}/ops`), audit = await hq.post(`${at}/ops/runs`, { templateId: lists.auditTemplates[0].id });
  const made = {
    thamel, delhi, dish, zone, codes: { track: pickup.code, delivery: delivery.code, cancelled: cancelled.code, booking: booking.code, help: complaint.code, catering: catering.code, gift: gift.code, bought: bought.code, room: room.code },
    sku: pack.sku, sticker, tableQr: qr, audit: audit.id, wait: sql(`SELECT "Code" FROM selling."WaitList" LIMIT 1`),
  };
  const empty = Object.entries({ ...made, ...made.codes }).filter(([, v]) => !v).map(([k]) => k);
  if (empty.length) throw new Error(`Nothing was made for: ${empty.join(", ")}`);
  writeFileSync(FILE, JSON.stringify(made));
}
