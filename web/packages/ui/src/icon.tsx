import { Armchair, BarChart3, Bell, Box, Calculator, ChefHat, ChevronDown, Circle, ClipboardCheck, Clock, Coins, CookingPot, CreditCard, Factory, Gift, GraduationCap, Handshake, KeyRound, Landmark, LayoutDashboard, LineChart, LogOut, Map, MapPin, Megaphone, MessageSquareWarning, Package, QrCode, Receipt, RefreshCw, Search, ScrollText, Settings, ShoppingBag, ShoppingCart, Soup, Star, Store, Tag, Trash2, TrendingUp, TriangleAlert, Truck, UserCog, Users, Utensils, Wallet, Wrench } from "lucide-react";
import type { LucideProps } from "lucide-react";

const ICONS: Record<string, React.ComponentType<LucideProps>> = { Armchair, BarChart3, Bell, Box, Calculator, ChefHat, ChevronDown, Circle, ClipboardCheck, Clock, Coins, CookingPot, CreditCard, Factory, Gift, GraduationCap, Handshake, KeyRound, Landmark, LayoutDashboard, LineChart, LogOut, Map, MapPin, Megaphone, MessageSquareWarning, Package, QrCode, Receipt, RefreshCw, Search, ScrollText, Settings, ShoppingBag, ShoppingCart, Soup, Star, Store, Tag, Trash2, TrendingUp, TriangleAlert, Truck, UserCog, Users, Utensils, Wallet, Wrench };

/** A Lucide icon by name, so the navigation list can stay plain data. Add new names to the import above. */
export function Icon({ name, ...props }: { name: string } & LucideProps) {
  const C = ICONS[name] ?? Circle;
  return <C size={18} strokeWidth={1.8} aria-hidden {...props} />;
}
