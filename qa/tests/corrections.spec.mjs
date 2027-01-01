// Putting things right: a wrong tap in the kitchen, a dish sent back, order hours, and somebody who leaves.
// At Lakeside, so the hours never close the restaurant the other stories order from.
import { as, DESKTOP, expect, test } from "../lib.mjs";

const lakeside = async () => (await as(null).get("/api/shop/outlets")).find(o => o.name.includes("Lakeside")).id;

test("a wrong tap in the kitchen goes back, and the manager takes a dish off the table's bill", async ({ open }) => {
  const id = await lakeside();
  const manager = as("lakeside.manager");
  const table = (await manager.get(`/api/outlets/${id}/tables`)).find(t => t.active && !t.tab);
  const tab = await manager.post(`/api/outlets/${id}/tables/${table.id}/tabs`, { covers: 2 });
  const [momo, tea] = (await manager.get(`/api/outlets/${id}/menu`)).filter(m => m.available !== false);
  const round = await manager.post(`/api/outlets/${id}/orders`, { type: "DineIn", tabId: tab.id, paymentMethod: "Tab", lines: [{ menuItemId: momo.id, quantity: 2 }, { menuItemId: tea.id, quantity: 1 }] });

  const kitchen = await open("lakeside.cook", { size: DESKTOP, path: "/outlet/kitchen" });
  const ticket = kitchen.locator(".kds-ticket").filter({ hasText: `#${round.number}` });
  const status = async () => (await manager.get(`/api/outlets/${id}/orders`)).find(o => o.id === round.id).status;
  await ticket.locator(".kds-start").click();
  await ticket.getByRole("button", { name: /go back one step/ }).click();
  await expect(ticket.locator(".kds-start")).toBeVisible();
  await ticket.locator(".kds-start").click();
  await ticket.locator(".kds-ready").click();
  await expect.poll(status).toBe("Ready");
  await ticket.locator(".kds-actions button").last().click();
  await expect.poll(status).toBe("Served");
  await kitchen.getByRole("button", { name: /Undo/ }).click();
  await expect.poll(status).toBe("Ready");
  await expect(ticket).toBeVisible();

  const desk = await open("lakeside.manager", { path: "/outlet/tables" });
  await desk.getByRole("button", { name: new RegExp(`\\b${table.name}\\b`) }).first().click();
  const sheet = desk.getByRole("dialog");
  await sheet.getByRole("combobox").last().selectOption({ label: `2 × ${momo.name} (order #${round.number})` });
  await sheet.getByLabel("Why?").fill("Sent back, cold");
  await sheet.getByRole("button", { name: "Take it off" }).click();
  await expect.poll(async () => (await manager.get(`/api/outlets/${id}/tabs/${tab.id}`)).remainingTotal).toBe(momo.price + tea.price);
});

test("the manager sets order hours, and customers see them", async ({ open }) => {
  const id = await lakeside();
  const desk = await open("lakeside.manager", { size: DESKTOP, path: "/outlet/pos" });
  await desk.getByRole("tab", { name: "Settings" }).or(desk.getByRole("button", { name: "Settings" })).first().click();
  // Two hours from now until three hours from now, in Kathmandu: closed at the moment, whenever the test runs.
  const at = h => new Date(Date.now() + h * 3600_000).toLocaleTimeString("en-GB", { timeZone: "Asia/Kathmandu", hour: "2-digit", minute: "2-digit" });
  const [from, to] = [at(2), at(3)];
  try {
    await desk.getByLabel("From", { exact: true }).fill(from);
    await desk.getByLabel("To", { exact: true }).fill(to);
    await desk.getByRole("button", { name: "Save hours" }).click();
    await expect(desk.getByRole("button", { name: "Take orders at any time" })).toBeVisible();
    const customer = await open(null, { path: `/order/${id}` });
    await expect(customer.getByText(`Online orders ${from} to ${to}`)).toBeVisible();
    await desk.getByRole("button", { name: "Take orders at any time" }).click();
    await expect.poll(async () => (await as(null).get(`/api/shop/outlets/${id}`)).open).toBe(true);
  } finally { await as("lakeside.manager").put(`/api/outlets/${id}/online-ordering`, { open: true, hours: "" }); }
});

test("somebody who left comes off the team, but stays on record", async ({ open }) => {
  const id = await lakeside();
  const name = `Hari ${Date.now()}`;
  await as("lakeside.manager").post(`/api/outlets/${id}/staff`, { name, role: "Cook", hourlyRate: 150 });
  const desk = await open("lakeside.manager", { size: DESKTOP, path: "/outlet/staff" });
  const row = desk.getByRole("row").filter({ hasText: name });
  await row.getByRole("button", { name: "Edit" }).click();
  await desk.getByLabel("First day").fill("2026-01-05");
  await desk.getByLabel(/^Last day/).fill("2026-06-30");
  await desk.getByRole("button", { name: "Save" }).click();
  await desk.getByText(/people? who left|person who left/).click();
  await expect(row).toContainText("last day 30 Jun 2026");
});
