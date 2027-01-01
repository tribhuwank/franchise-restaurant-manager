/** What a restaurant can have besides the outlet core. The same names as the server's Hosting/Parts.cs. */
export type Part = "Stock" | "Online" | "Staff" | "Accounts" | "Regulars" | "Hotel" | "Franchise";
export const PART_NAMES: Record<Part, string> = { Stock: "Stock and recipes", Online: "Online orders and delivery", Staff: "Staff", Accounts: "Accounts", Regulars: "Regular customers", Hotel: "Hotel", Franchise: "Franchise tools" };

/** Pages that belong to a part. A page that isn't here is in every restaurant. */
const PAGES: Record<Part, string[]> = {
  Stock: ["/outlet/menu-profit", "/outlet/buying", "/outlet/prime-cost", "/costing", "/suppliers", "/waste"],
  Online: ["/outlet/deliveries", "/outlet/rides", "/delivery", "/live", "/areas", "/catering-orders"],
  Staff: ["/outlet/shifts", "/outlet/payroll", "/outlet/food-safety", "/outlet/maintenance", "/payroll", "/training", "/equipment"],
  Accounts: ["/outlet/accounts", "/accounts"],
  Regulars: ["/wallets", "/gift-cards", "/offers", "/campaigns", "/ratings", "/complaints"],
  Hotel: ["/hotel-desk"],
  Franchise: ["/franchise", "/central-kitchen", "/ready-to-cook", "/royalties", "/franchise-sales"],
};

/** The part a page belongs to, if any. */
export const partOf = (path: string): Part | undefined => (Object.keys(PAGES) as Part[]).find(p => PAGES[p].some(h => path === h || path.startsWith(h + "/")));
/** Pages that don't work without another part too: a central kitchen books in and sends out what Stock and recipes lists. */
const ALSO: Record<string, Part> = { "/central-kitchen": "Stock" };
/** The part a restaurant would need to open this page. */
export const missing = (path: string, off: readonly string[] | undefined | null): Part | undefined => [partOf(path), ALSO[path]].find(p => p && off?.includes(p));
export const without = <T extends { href: string }>(pages: T[], off?: readonly string[] | null) => pages.filter(p => !missing(p.href, off));
