// What is sold by itself: the outlet core without the other parts, and the tax billing program, alone and connected to the app.
import { as, BILLING, data, DESKTOP, expect, healthy, PHONE, sql, test } from "../lib.mjs";

test("a day with only the outlet core: open the drawer, sell, cook, hand over, refund and read the day close", async ({ open }) => {
  const cashier = await open("lakeside.cashier", { parts: "none", path: "/outlet/pos" });
  await cashier.getByLabel("Opening float").fill("2000");
  await cashier.getByRole("button", { name: /^Open the drawer/ }).click();
  await expect(cashier.getByRole("button", { name: "Count and close" })).toBeVisible();
  await cashier.goto("/outlet/till");
  await cashier.getByRole("button", { name: /Peri peri fries/ }).first().click();
  await cashier.getByRole("button", { name: "Takeaway" }).click();
  await cashier.getByRole("button", { name: "Proceed order" }).click();
  await cashier.getByRole("dialog").getByLabel(/Cash given/).fill("1000");
  await cashier.getByRole("dialog").getByRole("button", { name: /^Paid by cash/ }).click();
  const number = /#(\d+)/.exec(await cashier.getByText(/Order #\d+/).textContent())[1];

  const kitchen = await open("lakeside.cook", { parts: "none", path: "/outlet/kitchen" });
  const ticket = kitchen.locator(".kds-ticket").filter({ hasText: `#${number}` });
  await ticket.locator(".kds-actions button").click();
  await ticket.locator(".kds-actions button", { hasText: "✓" }).click();
  await cashier.goto("/outlet/counter");
  await cashier.locator(".o-item").filter({ hasText: `#${number.slice(-3)}` }).getByRole("button", { name: "Handed over" }).click();

  const manager = await open("lakeside.manager", { parts: "none", path: "/outlet/pos" });
  await manager.getByText(`#${number}`).first().click();
  await manager.getByRole("button", { name: "Refund all" }).click();
  await manager.getByRole("dialog").getByRole("textbox").last().fill("Wrong dish");
  await manager.getByRole("dialog").getByRole("button", { name: /^Refund/ }).last().click();
  await expect.poll(() => sql(`SELECT count(*) FROM selling."Refunds" r JOIN selling."Orders" o ON o."Id" = r."OrderId" JOIN platform."Outlets" t ON t."Id" = o."OutletId" WHERE o."Number" = ${number} AND t."Name" = 'Lakeside'`)).toBe("1");
  await healthy(manager, "/outlet/day-close");
});

async function signInToBilling(open, size, username = "asha", password = "Billing-test-2083") {
  const page = await open(null, { size, path: BILLING });
  await page.getByLabel("Company code").fill("qa");
  await page.getByLabel("User name").fill(username);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("button", { name: "Sign out" })).toBeVisible();
  return page;
}
async function addBranch(page, code) {
  await page.goto(`${BILLING}/#settings`);
  await page.getByLabel("New code, like KTM").fill(code);
  const row = page.locator("form").filter({ has: page.getByRole("button", { name: "Add a branch" }) });
  await row.getByLabel("Name").fill(`Branch ${code}`);
  await row.getByRole("button").click();
  await expect(page.getByText("Branch added")).toBeVisible();
  await expect(row.getByLabel("Name")).toHaveValue(""); // the page has come up again, with the new branch
}
const book = async (page, name) => { await page.goto(`${BILLING}/#books`); await page.getByLabel("Book").selectOption({ label: name }); await page.getByRole("button", { name: "Show" }).click(); };

test("the billing program alone: a bill, money given back, a cancelled bill, a purchase and the tax books", async ({ open }) => {
  const page = await signInToBilling(open, PHONE);
  await addBranch(page, "KTM");
  const bill = async price => {
    await page.goto(`${BILLING}/#new`);
    await page.getByLabel("Branch").selectOption("KTM");
    await page.getByLabel("Item", { exact: true }).fill("Chicken momo");
    await page.getByLabel("Quantity").fill("2");
    await page.getByLabel("Price with VAT").fill(String(price));
    await page.getByRole("button", { name: "Make the bill" }).click();
    await page.waitForURL("**/#bill/**");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(/^Bill /);
    return (await page.getByRole("heading", { level: 1 }).textContent()).replace("Bill ", "");
  };
  const first = await bill(565); // 1,130 with VAT: 1,000 and 130
  await expect(page.locator("pre").first()).toContainText("130.00");
  await page.getByLabel("Amount, VAT included").fill("113");
  await page.getByLabel("Reason").first().fill("One plate was cold");
  await page.getByRole("button", { name: "Make a credit note" }).click();
  await expect(page.getByRole("heading", { name: "Credit notes" })).toBeVisible();

  const second = await bill(226);
  await page.getByLabel("Reason").last().fill("Typed twice");
  await page.getByRole("button", { name: "Cancel this bill" }).click();
  await expect(page.getByText("Bill cancelled")).toBeVisible();
  expect(second).not.toBe(first);

  await page.goto(`${BILLING}/#purchases`);
  const form = page.locator("form").filter({ has: page.getByRole("button", { name: "Enter the bill" }) });
  await form.getByLabel("Bill number").fill("S-77");
  await form.getByLabel("Supplier", { exact: true }).fill("Himal Poultry");
  await form.getByLabel("Supplier's PAN").fill("301234567");
  await form.getByLabel("Taxable, bought in Nepal").fill("1000");
  await form.getByLabel("VAT", { exact: true }).fill("130");
  await form.getByRole("button").click();
  await expect(page.getByRole("cell", { name: "Himal Poultry" })).toBeVisible();

  for (const [name, text] of [["Sales", first], ["Sales returns", first], ["Cancelled", second], ["Purchases", "S-77"]]) {
    await book(page, name);
    await expect(page.getByRole("cell", { name: text }).first()).toBeVisible();
  }
});

test("the billing program shows the page tapped last, even when an earlier one is slower", async ({ open }) => {
  const page = await signInToBilling(open, PHONE);
  await page.route("**/api/v1/bills?**", async r => { await new Promise(done => setTimeout(done, 1000)); await r.continue(); });
  const slow = page.waitForResponse("**/api/v1/bills?**");
  await page.goto(`${BILLING}/#help`);
  await page.goto(`${BILLING}/#bills`);
  await page.waitForRequest("**/api/v1/bills?**");
  await page.goto(`${BILLING}/#password`);
  await slow;
  await page.waitForTimeout(300);
  await expect(page.getByRole("heading", { name: "Change password" })).toBeVisible();
});

test("every page of the billing program, and a tax officer who can only look", async ({ open }) => {
  const admin = await signInToBilling(open, DESKTOP);
  for (const path of ["bills", "new", "purchases", "books", "settings", "log", "help", "password"]) await healthy(admin, `${BILLING}/#${path}`);
  await admin.goto(`${BILLING}/#settings`);
  const form = admin.locator("form").filter({ has: admin.getByRole("button", { name: "Add a person" }) });
  await form.getByLabel("User name").fill("officer");
  await form.getByLabel("Name", { exact: true }).fill("Tax officer");
  await form.locator("select[name=role]").selectOption("Auditor");
  await form.getByLabel("First password").fill("Look-only-2083");
  await form.getByRole("button").click();
  await expect(admin.getByText("Person added")).toBeVisible();

  const officer = await signInToBilling(open, PHONE, "officer", "Look-only-2083");
  await officer.getByLabel("Current password").fill("Look-only-2083");
  await officer.getByLabel("New password, at least 10 characters").fill("Look-again-2083");
  await officer.getByLabel("New password again").fill("Look-again-2083");
  await officer.getByRole("button", { name: "Change password" }).click();
  await expect(officer.getByRole("link", { name: "Tax books" })).toBeVisible();
  for (const name of ["New bill", "Settings"]) await expect(officer.getByRole("link", { name })).toHaveCount(0);
  for (const path of ["bills", "purchases", "books", "log"]) await healthy(officer, `${BILLING}/#${path}`);
  await expect(officer.getByRole("button", { name: "Enter the bill" })).toHaveCount(0);
  const refused = await officer.request.post(`${BILLING}/api/v1/bills`, { data: { branch: "KTM", saleRef: "x", lines: [{ name: "Momo", quantity: 1, unitPrice: 100 }] } });
  expect(refused.status()).toBe(403);
});

test("an outlet connected to the billing program: the sale is billed there, and a refund gets its credit note", async ({ open }) => {
  const admin = await signInToBilling(open, DESKTOP);
  await addBranch(admin, "PKR");
  await admin.getByLabel("Program", { exact: true }).fill("Lakeside till");
  await admin.getByLabel("May bill for").selectOption("PKR");
  await admin.getByRole("button", { name: "Make a key" }).click();
  const key = (await admin.locator(".key").textContent()).trim();

  const manager = await open("lakeside.manager", { size: DESKTOP, path: "/outlet/tax-books" });
  await manager.getByRole("switch", { name: /Make tax invoices on the billing server/ }).click();
  await manager.getByLabel("Key from the billing server").fill(key);
  await manager.getByRole("button", { name: "Check and connect" }).click();
  await expect(manager.getByText("Test Foods Pvt Ltd, PAN 600000001, branch PKR.")).toBeVisible();

  const till = as("lakeside.cashier"), boss = as("lakeside.manager"), at = `/api/outlets/${(await as("hq").get("/api/outlets")).find(o => o.name === "Lakeside").id}`;
  const order = await till.post(`${at}/orders`, { type: "Takeaway", paymentMethod: "Cash", lines: [{ menuItemId: data().dish, quantity: 1 }] });
  const invoice = await till.post(`${at}/orders/${order.id}/invoice`, {});
  expect(JSON.stringify(invoice)).toContain("PKR");
  const bills = await admin.request.get(`${BILLING}/api/v1/bills?search=PKR`).then(r => r.json());
  expect(bills).toHaveLength(1);
  expect(bills[0].total).toBe(order.total);
  await boss.post(`${at}/orders/${order.id}/refunds`, { amount: order.total, reason: "Wrong dish" });
  await expect.poll(async () => (await admin.request.get(`${BILLING}/api/v1/bills/${bills[0].id}`).then(r => r.json())).creditNotes.length).toBe(1);
});
