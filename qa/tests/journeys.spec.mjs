// A day at the restaurant, pressed through the screens the way people do it. Each test is one story across several people's phones.
import { as, data, DESKTOP, expect, sql, test } from "../lib.mjs";

const HERE = { latitude: 27.7154, longitude: 85.3123 };
let dish = 0;
/** Puts dishes in the basket and fills in the checkout as far as the payment. Returns the page there. */
async function checkout(open, { name, phone, deliver }) {
  const page = await open(null, { path: `/order/${data().thamel}`, location: HERE });
  await page.locator(".add").nth(dish++ % 2).click();
  await page.locator(".cta .go").click();
  await page.getByRole("button", { name: "Deliver to me" }).click();
  // Changing your mind while the map is still moving once broke the page.
  await page.getByRole("button", { name: "I'll pick it up" }).click();
  if (deliver) {
    await page.getByRole("button", { name: "Deliver to me" }).click();
    await page.getByRole("button", { name: /Share my location/ }).click();
    await page.getByRole("radio", { name: /^Within 3 km/ }).check();
    await page.getByLabel("Delivery address").fill("House 12, Thamel Marg");
  }
  await page.getByLabel("Name", { exact: true }).fill(name);
  await page.getByLabel("Mobile number").fill(phone);
  return page;
}
const orderNumber = async page => /#(\d+)/.exec(await page.getByText(/^Order #\d+/).first().textContent())[1];
/** The kitchen screen: starts the ticket and marks it ready. */
async function cook(open, number) {
  const kitchen = await open("thamel.cook", { size: DESKTOP, path: "/outlet/kitchen" });
  const ticket = kitchen.locator(".kds-ticket").filter({ hasText: `#${number}` });
  await ticket.locator(".kds-actions button").click();
  await ticket.locator(".kds-actions button", { hasText: "✓" }).click();
  await expect(kitchen.locator(".kds-lane", { hasText: "Ready" }).locator(".kds-ticket").filter({ hasText: `#${number}` })).toBeVisible();
}

test("a delivery: ordered on the website, cooked, carried and paid in cash", async ({ open }) => {
  const customer = await checkout(open, { name: "Sunita Gurung", phone: "9841555001", deliver: true });
  await customer.getByRole("button", { name: /^Place order/ }).click();
  await customer.waitForURL("**/track/**");
  const number = await orderNumber(customer);
  await cook(open, number);

  const rider = await open("thamel.rider", { path: "/outlet/rides", location: HERE });
  const duty = rider.getByRole("switch").first();
  if (await duty.getAttribute("aria-checked") !== "true") await duty.click();
  await rider.locator(".o-item").filter({ hasText: `#${number.slice(-3)}` }).getByRole("button", { name: "Take it" }).click();
  const ride = rider.getByRole("article").filter({ hasText: `#${number}` });
  await ride.getByRole("button", { name: "Picked up" }).click();
  await expect(customer.getByRole("heading", { name: /on the way|Arriving/i }).or(customer.getByText(/on its way|on the way/i)).first()).toBeVisible({ timeout: 25_000 });
  await ride.getByRole("button", { name: "Delivered" }).click();
  await rider.getByRole("dialog").getByRole("button", { name: "Delivered" }).click(); // the cash in hand is filled in
  await expect(customer.getByRole("heading", { name: "Delivered. Enjoy your meal!" })).toBeVisible({ timeout: 25_000 });

  // The rider now owes the restaurant that cash, and the manager takes it in.
  const owed = Number(sql(`SELECT "Total" FROM selling."Orders" WHERE "Number" = ${number} AND "OutletId" = ${data().thamel}`));
  expect(owed).toBeGreaterThan(0);
  const manager = await open("thamel.manager", { size: DESKTOP, path: "/outlet/deliveries" });
  await manager.getByRole("button", { name: "Take cash in" }).first().click();
  await expect(manager.getByRole("button", { name: "Take cash in" })).toHaveCount(0);
});

test("a pickup paid with eSewa, and its receipt", async ({ open }) => {
  const customer = await checkout(open, { name: "Bikash Lama", phone: "9841555002" });
  await customer.getByText(/^eSewa/).click();
  await customer.getByRole("button", { name: /^Pay with eSewa/ }).click();
  await customer.waitForURL(/track|pay\/esewa/, { timeout: 20_000 });
  if (!customer.url().includes("/track/")) await customer.getByRole("link").first().click();
  await expect(customer.getByRole("heading", { name: /^Thanks, Bikash/ })).toBeVisible({ timeout: 20_000 });
  await customer.locator(".receipt summary").click();
  await expect(customer.locator(".receipt")).toContainText("eSewa");
});

test("a customer cancels before cooking starts", async ({ open }) => {
  const customer = await checkout(open, { name: "Kiran Shah", phone: "9841555003" });
  await customer.getByRole("button", { name: /^Place order/ }).click();
  await customer.waitForURL("**/track/**");
  customer.on("dialog", d => d.accept());
  await customer.getByRole("button", { name: /Cancel/ }).click();
  await expect(customer.getByRole("heading", { name: "This order was cancelled" })).toBeVisible();
});

test("a table: seated, served, billed and freed", async ({ open }) => {
  const table = (await as("thamel.cashier").get(`/api/outlets/${data().thamel}/tables`)).filter(t => t.active && !t.tab).at(-1);
  const waiter = await open("thamel.tablemanager", { path: "/outlet/floor" });
  await waiter.getByRole("button", { name: new RegExp(`\\b${table.name}\\b`) }).first().click();
  await waiter.getByRole("button", { name: /^Seat 2 guests/ }).click();
  await waiter.waitForURL("**/outlet/till**");
  await waiter.getByRole("button", { name: /Cold coffee/ }).first().click();
  await waiter.getByRole("button", { name: "Send to kitchen" }).click();
  await waiter.getByRole("dialog").getByRole("button", { name: "Send to kitchen" }).click();
  const number = /#(\d+)/.exec(await waiter.getByText(/Order #\d+/).textContent())[1];
  await waiter.getByRole("button", { name: "Next order" }).click();
  await cook(open, number);
  await waiter.goto("/outlet/floor");
  await waiter.locator(".o-item").filter({ hasText: "Cold coffee" }).filter({ hasText: table.name }).getByRole("button", { name: "Served" }).click();

  const cashier = await open("thamel.cashier", { size: DESKTOP, path: "/outlet/counter" });
  await cashier.locator(".o-item").filter({ has: cashier.locator(".o-avatar", { hasText: new RegExp(`^${table.name}$`) }) }).getByRole("button", { name: "Bill" }).click();
  await cashier.getByRole("dialog").getByRole("button", { name: /^Paid by cash/ }).click();
  await expect.poll(async () => (await as("thamel.cashier").get(`/api/outlets/${data().thamel}/tables`)).find(t => t.id === table.id).tab?.remainingTotal ?? 0).toBe(0);
});

test("the counter: a cash sale, handed over, then refunded by the manager", async ({ open }) => {
  const cashier = await open("thamel.cashier", { size: DESKTOP, path: "/outlet/till" });
  await cashier.getByRole("button", { name: /Peri peri fries/ }).first().click();
  await cashier.getByRole("button", { name: "Takeaway" }).click();
  await cashier.getByRole("button", { name: "Proceed order" }).click();
  const sheet = cashier.getByRole("dialog");
  await sheet.getByLabel(/Cash given/).fill("1000");
  await expect(sheet.getByText(/Change to give/)).toBeVisible();
  await sheet.getByRole("button", { name: /^Paid by cash/ }).click();
  const number = /#(\d+)/.exec(await cashier.getByText(/Order #\d+/).textContent())[1];
  await cashier.getByRole("button", { name: "Next order" }).click();
  await cook(open, number);
  await cashier.goto("/outlet/counter");
  await cashier.locator(".o-item").filter({ hasText: `#${number.slice(-3)}` }).getByRole("button", { name: "Handed over" }).click();

  const manager = await open("thamel.manager", { size: DESKTOP, path: "/outlet/pos" });
  await manager.getByText(`#${number}`).first().click();
  await manager.getByRole("button", { name: "Refund all" }).click();
  await manager.getByRole("dialog").getByRole("textbox").last().fill("Wrong dish");
  await manager.getByRole("dialog").getByRole("button", { name: /^Refund/ }).last().click();
  await expect.poll(() => sql(`SELECT count(*) FROM selling."Refunds" r JOIN selling."Orders" o ON o."Id" = r."OrderId" WHERE o."Number" = ${number} AND o."OutletId" = ${data().thamel}`)).toBe("1");
});

test("a guest orders from the table's QR code and asks for the bill", async ({ open }) => {
  const guest = await open(null, { path: `/t/${data().tableQr}` });
  await guest.locator(".add").first().click();
  await guest.locator(".go").first().click();
  await expect(guest.getByRole("tab", { name: /Your table · / })).toBeVisible();
  await guest.getByRole("button", { name: /Ask for the bill/ }).click();
  const cashier = await open("thamel.cashier", { size: DESKTOP, path: "/outlet/counter" });
  await expect(cashier.getByText(/wants the bill/)).toBeVisible();
});

test("a table booked on the website shows at the outlet, and can be cancelled", async ({ open }) => {
  const guest = await open(null, { path: `/book/${data().thamel}` });
  await guest.getByRole("button", { name: "Tomorrow" }).click();
  await guest.locator(".slots button:enabled").first().click();
  await guest.getByLabel("Your name").fill("Prakash Thapa");
  await guest.getByLabel("Mobile number").fill("9841555004");
  await guest.locator(".card .go").click();
  await guest.waitForURL("**/booking/**");
  const outlet = await as("thamel.manager").get(`/api/outlets/${data().thamel}/bookings?date=${new Date(Date.now() + 86_400_000 + 20_700_000).toISOString().slice(0, 10)}`);
  expect(JSON.stringify(outlet)).toContain("Prakash Thapa");
  guest.on("dialog", d => d.accept());
  await guest.getByRole("button", { name: "Cancel booking" }).click();
  await expect(guest.getByRole("button", { name: "Cancel booking" })).toHaveCount(0);
});

test("a complaint: sent, answered by the manager, and read by the customer", async ({ open }) => {
  const customer = await open(null, { path: "/help" });
  await customer.getByLabel("Outlet").selectOption({ label: await customer.getByLabel("Outlet").locator("option", { hasText: "Thamel" }).textContent() });
  await customer.getByRole("button", { name: "Late delivery" }).click();
  await customer.getByLabel("What happened").fill("It came an hour late and nobody called.");
  await customer.getByLabel("Your name").fill("Rita Magar");
  await customer.getByLabel("Mobile number").fill("9841555005");
  await customer.getByRole("button", { name: "Send", exact: true }).click();
  await customer.waitForURL(/\/help\/.+/);
  const manager = await open("thamel.manager", { size: DESKTOP, path: "/outlet/customers" });
  await manager.getByRole("tab", { name: /Complaints/ }).click();
  await manager.getByRole("button", { name: /Rita Magar/ }).click();
  await manager.getByLabel("Reply").fill("Sorry, our rider had a puncture.");
  await manager.getByRole("button", { name: "Save reply" }).click();
  await expect(manager.getByText("Reply sent")).toBeVisible();
  await customer.reload();
  await expect(customer.getByText("Sorry, our rider had a puncture.")).toBeVisible();
});

test("a new customer signs up, saves an address, signs out and in again, and deletes the account", async ({ open }) => {
  const page = await open(null, { path: "/account" });
  const signIn = async isNew => {
    await page.getByLabel("Mobile number").fill("9841555006");
    await page.getByRole("button", { name: "Continue" }).click();
    await page.getByRole("button", { name: isNew ? "New here" : "I have an account" }).click();
    if (isNew) await page.getByLabel("Name", { exact: true }).fill("Nabin Karki");
    await page.getByLabel("Password").fill("a long password 1");
    await page.locator("form .go").click();
    await expect(page.getByRole("heading", { name: "Namaste, Nabin" })).toBeVisible();
  };
  let wallets = 0;
  page.on("request", r => { if (r.method() === "GET" && r.url().endsWith("/account/wallet")) wallets++; });
  await signIn(true);
  await expect.poll(() => wallets).toBe(1);
  await page.getByLabel("Address", { exact: true }).fill("Lazimpat 2, Kathmandu");
  await page.getByRole("button", { name: "Save address" }).click();
  await expect(page.getByText("Lazimpat 2, Kathmandu")).toBeVisible();
  await page.getByRole("button", { name: "Sign out" }).click();
  await expect(page.getByLabel("Mobile number")).toBeVisible();
  expect(wallets, "a new address is no reason to ask for the wallet again").toBe(1);
  await signIn(false);
  await expect(page.getByText("Lazimpat 2, Kathmandu")).toBeVisible();
  await page.getByRole("button", { name: "Delete my account" }).click();
  await page.getByLabel(/Your password, to confirm/).fill("a long password 1");
  await page.getByRole("button", { name: "Delete for good" }).click();
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  expect(sql(`SELECT count(*) FROM selling."CustomerAccounts" WHERE "Phone" LIKE '%9841555006'`)).toBe("0");
});

test("a hotel guest: booked, registered, checked in, charged and checked out", async ({ open }) => {
  const desk = await open("thamel.frontdesk", { size: DESKTOP, path: "/hotel-desk/front-desk" });
  await desk.getByRole("button", { name: "Book a room" }).click();
  const sheet = desk.getByRole("dialog");
  await sheet.getByRole("button", { name: /Deluxe/ }).click();
  await sheet.getByLabel("Guest's name").fill("Hari Shrestha");
  await sheet.getByRole("textbox", { name: "Phone" }).fill("9841555007");
  await sheet.getByRole("button", { name: /^Book 1 night/ }).click();
  const stay = desk.getByRole("dialog");
  await stay.getByLabel("Name, as on the document").fill("Hari Shrestha");
  await stay.getByLabel("Number on it").fill("27-01-70-01234");
  await stay.getByLabel("Permanent address").fill("Ilam-4, Ilam");
  await stay.getByRole("textbox", { name: "Phone" }).first().fill("9841555007");
  await stay.getByRole("button", { name: "Add to the register" }).click();
  await stay.getByRole("button", { name: /^10\d/ }).first().click();
  if (await stay.getByRole("checkbox").count()) await stay.getByRole("checkbox").first().check();
  await stay.getByRole("button", { name: /^Check/ }).click();
  await stay.getByRole("tab", { name: "Bill" }).click();
  await stay.getByRole("button", { name: "Add an extra" }).click();
  await stay.getByLabel("What").fill("Laundry");
  await stay.getByLabel(/^Price each/).fill("500");
  await stay.getByRole("button", { name: "Add to the bill" }).click();
  await expect(stay.getByText("Laundry")).toBeVisible();
  await stay.getByRole("button", { name: "Check out" }).click();
  await stay.locator(".o-btn.primary.big").click();
  await expect(stay.getByRole("heading", { name: "Tax invoice" })).toBeVisible();
  await expect(stay.getByRole("button", { name: "Not yet" }), "the check-out form goes away").toHaveCount(0);
  await expect.poll(() => sql(`SELECT "Status" FROM hotel."Stays" WHERE "GuestName" = 'Hari Shrestha'`)).toBe("CheckedOut");
});

test("signing in: everyone lands on their own page, a wrong password is refused, and nobody sees another job's pages", async ({ open }) => {
  const page = await open(null, { path: "/outlet" });
  const enter = async (user, password) => {
    await page.getByLabel("Username").fill(user);
    await page.getByLabel("Password").fill(password);
    await page.getByRole("button", { name: "Sign in" }).click();
  };
  await enter("thamel.cook", "not the password");
  await expect(page.locator(".err")).toBeVisible();
  expect(page.problems.splice(0)).toHaveLength(1); // the refusal itself
  await enter("thamel.cook", "ChangeMe123!");
  await page.waitForURL("**/outlet/kitchen");
  await page.goto("/outlet/accounts");
  await expect(page.getByText(/Profit|Expenses/)).toHaveCount(0);
  await page.goto("/sales"); // head office asks for its own sign-in
  await expect(page.getByLabel("Password")).toBeVisible();
});
