// Which screens each role sees, and which four go on the bottom bar. The rest are on the "More" screen.
// Keep in step with the API's roles: a screen a role can't use is never shown.
export type Role = 'Owner' | 'HeadOffice' | 'Manager' | 'Cashier' | 'Cook' | 'Rider';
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
  tables: ['Manager', 'Cashier'],
  orders: ['Manager', 'Cashier'],
  deliveries: ['Manager', 'Cashier', 'Rider'],
  kitchen: ['Manager', 'Cashier', 'Cook', 'Owner', 'HeadOffice'],
  stock: ['Manager', 'Cook'],
  rota: ['Owner', 'HeadOffice', 'Manager', 'Cashier', 'Cook', 'Rider'],
  sales: ['Manager'],
  staff: ['Manager'],
  hotel: ['Manager', 'Cashier'],
  printer: ['Manager', 'Cashier'],
};

// The bar shows a role's busiest screens first.
const BAR: Record<Role, ScreenKey[]> = {
  Manager: ['index', 'tables', 'kitchen', 'sales'],
  Cashier: ['index', 'tables', 'orders', 'deliveries'],
  Cook: ['kitchen', 'stock', 'rota'],
  Rider: ['deliveries', 'rota'],
  Owner: ['kitchen', 'rota'],
  HeadOffice: ['kitchen', 'rota'],
};

export const canSee = (role: string | undefined, key: ScreenKey) => !!role && ACCESS[key].includes(role as Role);
export const barFor = (role: string | undefined): ScreenKey[] => (role && BAR[role as Role]) || ['rota'];
/** Everything else the role can open, for the More screen. */
export const moreFor = (role: string | undefined): ScreenKey[] =>
  (Object.keys(SCREENS) as ScreenKey[]).filter(k => canSee(role, k) && !barFor(role).includes(k));
