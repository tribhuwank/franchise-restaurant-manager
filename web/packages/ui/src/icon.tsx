import { Sparkles, Crown, Flame, MessageCircle, UserPlus, Send, Pencil, ArrowLeft, Banknote, Bike, CalendarDays, Check, ChevronRight, Menu, Phone, Plus, Printer, Sunrise, X, Moon, Inbox, BookOpen, HandCoins, Undo2, ArrowDown, ArrowUp, Armchair, BarChart3, Bell, Box, Building2, Calculator, ChefHat, ChevronDown, Circle, ClipboardCheck, Clock, Coins, CookingPot, CreditCard, Factory, Flag, Gift, GraduationCap, Handshake, KeyRound, Landmark, LayoutDashboard, LifeBuoy, LineChart, ListChecks, LogOut, Map, MapPin, Megaphone, MessageSquareWarning, Minus, Package, QrCode, Receipt, RefreshCw, Search, ScrollText, Settings, ShieldCheck, ShoppingBag, ShoppingCart, Soup, Star, Store, Tag, Trash2, TrendingUp, TriangleAlert, Truck, UserCog, Users, Utensils, Wallet, Wrench, Thermometer, Repeat } from "lucide-react";
import type { LucideProps } from "lucide-react";

const ICONS: Record<string, React.ComponentType<LucideProps>> = { Sparkles, Crown, Flame, MessageCircle, UserPlus, Send, Pencil, ArrowLeft, Banknote, Bike, CalendarDays, Check, ChevronRight, Menu, Phone, Plus, Printer, Sunrise, X, Moon, Inbox, BookOpen, HandCoins, Undo2, ArrowDown, ArrowUp, Armchair, BarChart3, Bell, Box, Building2, Calculator, ChefHat, ChevronDown, Circle, ClipboardCheck, Clock, Coins, CookingPot, CreditCard, Factory, Flag, Gift, GraduationCap, Handshake, KeyRound, Landmark, LayoutDashboard, LifeBuoy, LineChart, ListChecks, LogOut, Map, MapPin, Megaphone, MessageSquareWarning, Minus, Package, QrCode, Receipt, RefreshCw, Search, ScrollText, Settings, ShieldCheck, ShoppingBag, ShoppingCart, Soup, Star, Store, Tag, Trash2, TrendingUp, TriangleAlert, Truck, UserCog, Users, Utensils, Wallet, Wrench, Thermometer, Repeat };

/** A Lucide icon by name, so the navigation list can stay plain data. Add new names to the import above. */
export function Icon({ name, ...props }: { name: string } & LucideProps) {
  const C = ICONS[name] ?? Circle;
  return <C size={18} strokeWidth={1.8} aria-hidden {...props} />;
}
