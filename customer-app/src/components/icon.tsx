import { Bell, CalendarDays, Check, ChevronLeft, ChevronRight, Gift, LifeBuoy, LocateFixed, MapPin, Minus, Phone, Plus, ReceiptText, ShieldCheck, ShoppingBag, Soup, Star, Trash2, User, UtensilsCrossed, X, type LucideIcon } from 'lucide-react-native';

const ICONS = { Bell, CalendarDays, Check, ChevronLeft, ChevronRight, Gift, LifeBuoy, LocateFixed, MapPin, Minus, Phone, Plus, ReceiptText, ShieldCheck, ShoppingBag, Soup, Star, Trash2, User, UtensilsCrossed, X } satisfies Record<string, LucideIcon>;
export type IconName = keyof typeof ICONS;

/** A Lucide icon by name (free, ISC licence). */
export function Icon({ name, color, size = 22, fill = 'none' }: { name: IconName; color: string; size?: number; fill?: string }) {
  const C = ICONS[name];
  return <C color={color} size={size} strokeWidth={1.9} fill={fill} />;
}
