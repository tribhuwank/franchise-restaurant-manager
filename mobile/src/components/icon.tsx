import { Armchair, BarChart3, BedDouble, Bike, CalendarClock, ChefHat, Ellipsis, ListChecks, Package, Printer, Receipt, Search, ShoppingBag, Users, type LucideIcon } from 'lucide-react-native';

const ICONS: Record<string, LucideIcon> = { Armchair, BarChart3, BedDouble, Bike, CalendarClock, ChefHat, Ellipsis, ListChecks, Package, Printer, Receipt, Search, ShoppingBag, Users };

/** A Lucide icon by name (free, ISC licence). Add new names to the import above. */
export function Icon({ name, color, size = 22 }: { name: string; color: string; size?: number }) {
  const C = ICONS[name] ?? Ellipsis;
  return <C color={color} size={size} strokeWidth={1.9} />;
}
