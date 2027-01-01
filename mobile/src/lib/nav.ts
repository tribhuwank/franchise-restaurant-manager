// Which screens each role sees, and which four go on the bottom bar. The rest are on the "More" screen.
// Keep in step with the API's roles: a screen a role can't use is never shown.
export type Role = 'Owner' | 'HeadOffice' | 'Manager' | 'Cashier' | 'Cook' | 'Rider' | 'FrontDesk' | 'TableManager';
export type ScreenKey = 'index' | 'tables' | 'orders' | 'deliveries' | 'kitchen' | 'stock' | 'rota' | 'sales' | 'staff' | 'printer' | 'hotel';

export const SCREENS: Record<ScreenKey, { title: string; icon: string; hint: string }> = {
  index: { title: 'POS', icon: 'ShoppingBag', hint: 'Take counter, takeaway and delivery orders' },
  tables: { title: 'Tables', icon: 'Armchair', hint: 'Open tables, add rounds, split the bill' },
  orders: { title: 'Orders', icon: 'Receipt', hint: "Today's orders, refunds and receipts" },
  deliveries: { title: 'Deliveries', icon: 'Bike', hint: 'Riders, delivery areas and cash' },
  kitchen: { title: 'Kitchen', icon: 'ChefHat', hint: 'Tickets to cook, in the order they came' },
  stock: { title: 'Stock', icon: 'Package', hint: 'Counts, waste and reorders' },
  rota: { title: 'Rota', icon: 'CalendarClock', hint: 'Shifts, clock in and pay' },
  sales: { title: 'Sales', icon: 'BarChart3', hint: "How today is going against target" },
  staff: { title: 'Staff', icon: 'Users', hint: 'People, accounts and reset codes' },
  hotel: { title: 'Hotel', icon: 'BedDouble', hint: 'Rooms, bookings, check-in and guest bills' },
  printer: { title: 'Printer', icon: 'Printer', hint: 'Receipt printer and cash drawer' },
};

const ACCESS: Record<ScreenKey, Role[]> = {
  index: ['Manager', 'Cashier'],
  tables: ['Manager', 'Cashier', 'TableManager'],
  orders: ['Manager', 'Cashier'],
  deliveries: ['Manager', 'Cashier', 'Rider'],
  kitchen: ['Manager', 'Cashier', 'Cook', 'Owner', 'HeadOffice'],
  stock: ['Manager', 'Cook'],
  rota: ['Owner', 'HeadOffice', 'Manager', 'Cashier', 'Cook', 'Rider', 'FrontDesk', 'TableManager'],
  sales: ['Manager'],
  staff: ['Manager'],
  hotel: ['Manager', 'Cashier', 'FrontDesk'],
  printer: ['Manager', 'Cashier', 'FrontDesk'],
};

// The bar shows a role's busiest screens first.
const BAR: Record<Role, ScreenKey[]> = {
  Manager: ['index', 'tables', 'kitchen', 'sales'],
  Cashier: ['index', 'tables', 'orders', 'deliveries'],
  TableManager: ['tables', 'rota'],
  Cook: ['kitchen', 'stock', 'rota'],
  Rider: ['deliveries', 'rota'],
  Owner: ['kitchen', 'rota'],
  HeadOffice: ['kitchen', 'rota'],
  FrontDesk: ['hotel', 'rota', 'printer'],
};
// At a hotel without a restaurant these are all there is, and they fit on the bar.
const HOTEL_ONLY: ScreenKey[] = ['hotel', 'rota', 'staff', 'printer'];

/** What an outlet has: rooms for guests, and whether that is all it has. A manager sets both on the outlet website. */
export type Place = { hotel?: boolean; hotelOnly?: boolean; off?: string[] } | null | undefined;

/** What a restaurant can have besides the outlet core. The same names as the server's Hosting/Parts.cs. */
export type Part = 'Stock' | 'Online' | 'Staff' | 'Accounts' | 'Regulars' | 'Hotel' | 'Franchise';
export const has = (place: Place, part: Part) => !place?.off?.includes(part);
// The shifts screen also has the checklists, so it stays without the staff part. A hotel has no checklists there.
const PART: Partial<Record<ScreenKey, Part>> = { deliveries: 'Online', stock: 'Stock', hotel: 'Hotel' };
/** A screen's name and what it's for, at this outlet. */
export const screenAt = (key: ScreenKey, place?: Place) =>
  key === 'rota' && !has(place, 'Staff') ? { title: 'Checklists', icon: 'ListChecks', hint: 'Opening and closing checks' } : SCREENS[key];

export function canSee(role: string | undefined, key: ScreenKey, place?: Place) {
  if (!role || !ACCESS[key].includes(role as Role)) return false;
  const part = PART[key] ?? (key === 'rota' && place?.hotelOnly ? 'Staff' : undefined);
  if (part && !has(place, part)) return false;
  if (place?.hotelOnly) return HOTEL_ONLY.includes(key);
  return key !== 'hotel' || role === 'FrontDesk' || !!place?.hotel;
}
/** The jobs a manager may give out at their outlet, by what the place has. */
export const rolesToGive = (place?: Place): Role[] =>
  place?.hotelOnly ? ['FrontDesk', 'Cashier'] : ['TableManager', 'Cashier', 'Cook', ...(has(place, 'Online') ? ['Rider' as const] : []), ...(place?.hotel ? ['FrontDesk' as const] : [])];
export const barFor = (role: string | undefined, place?: Place): ScreenKey[] => {
  const bar = (place?.hotelOnly ? HOTEL_ONLY : BAR[role as Role] ?? []).filter(k => canSee(role, k, place));
  // Everybody lands somewhere, also when their whole job is in a part that was switched off.
  return bar.length ? bar : ['rota'];
};
/** Everything else the role can open, for the More screen. */
export const moreFor = (role: string | undefined, place?: Place): ScreenKey[] =>
  (Object.keys(SCREENS) as ScreenKey[]).filter(k => canSee(role, k, place) && !barFor(role, place).includes(k));
