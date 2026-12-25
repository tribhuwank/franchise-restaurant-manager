"use client";
import { useState } from "react";
import { API_URL } from "@ng/ui/api";
import type { ShopItem } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** A dish's photo beside its name; nothing when it has none or it can't load. */
export function DishPhoto({ dish }: { dish: ShopItem }) {
  const [broken, setBroken] = useState<string | null>(null);
  if (!dish.photoUrl || dish.photoUrl === broken) return null;
  // eslint-disable-next-line @next/next/no-img-element -- served by the API
  return <img className="dish-pic" src={API_URL + dish.photoUrl} alt="" width={84} height={84} loading="lazy" decoding="async" onError={() => setBroken(dish.photoUrl ?? null)} />;
}

/** Says so when any of these dishes shows a stock photo instead of the restaurant's own. */
export function PhotoNote({ dishes }: { dishes: ShopItem[] }) {
  const { t } = useShopT();
  const shown = dishes.filter(d => d.photoUrl);
  const stock = shown.filter(d => d.photoIsSample).length;
  if (stock === 0) return null;
  return <p className="muted photo-note">{stock === shown.length ? t("Photos are for illustration. Your dish may look different.") : t("Some photos are for illustration. Your dish may look different.")}</p>;
}
