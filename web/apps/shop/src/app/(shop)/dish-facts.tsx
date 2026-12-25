"use client";
import type { ShopItem } from "@/lib/shop";
import { useShopT } from "@/lib/shop-i18n";

/** Vegetarian or not, with India's mark (a green dot or a brown triangle in a square), and the allergens the restaurant listed. */
export function DishFacts({ dish }: { dish: ShopItem }) {
  const { t } = useShopT();
  const meat = dish.diet === "Non-vegetarian";
  if (!dish.diet && !dish.allergens?.length) return null;
  return (
    <span className="muted dish-facts">
      {dish.diet && <span className="diet"><svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true" color={meat ? "#8a3b12" : "#0a7d2c"}>
        <rect x="1" y="1" width="14" height="14" fill="#fff" stroke="currentColor" strokeWidth="2" />
        {meat ? <path d="M8 4 12.5 12h-9z" fill="currentColor" /> : <circle cx="8" cy="8" r="3.6" fill="currentColor" />}</svg>{t(dish.diet)}</span>}
      {!!dish.allergens?.length && <span>{t("Contains: {list}", { list: dish.allergens.map(a => t(a)).join(", ") })}</span>}
    </span>
  );
}

/** A dish with nothing listed may still have allergens, so the menu always says so. */
export function AllergyNote({ phone }: { phone?: string | null }) {
  const { t } = useShopT();
  return <p className="muted photo-note">{t("Allergic to something? Ask the restaurant before you order, even if a dish lists nothing.")}{phone && <> <a href={`tel:${phone}`}>{phone}</a></>}</p>;
}
