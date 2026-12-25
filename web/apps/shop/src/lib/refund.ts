// What a customer reads about money coming back, and who they can call. Shared by the website and the customer app.
export type Refund = { amount: number; method: string; status: string; at: string };

/** Never says the money is back before the server does: Returned only comes once the provider or the staff have sent it. */
export const REFUND_WORDS: Record<string, { title: string; body: string }> = {
  Due: { title: "Refund not sent yet", body: "The restaurant still has to send this money back to you." },
  Sending: { title: "Being returned", body: "The restaurant has started your refund. This changes when the money has been sent." },
  Returned: { title: "Money returned", body: "If you can't see it, call the restaurant." },
  Failed: { title: "The refund didn't go through", body: "The restaurant has to send it again. Call them if you don't hear back." },
};
export const refundWords = (status: string) => REFUND_WORDS[status] ?? REFUND_WORDS.Sending;

/** Where the money goes, for the methods whose own name isn't what a customer calls them. */
export const REFUND_PLACES: Record<string, string> = { Wallet: "Nepali Grains wallet", GiftCard: "Gift card", Credit: "Khata", QR: "Bank or wallet QR", Cash: "Cash", Card: "Card" };
export const refundPlace = (method: string) => REFUND_PLACES[method] ?? method;

/** The restaurant's number stays on every order. The server stops giving the rider's once the delivery is over. */
export const callNumbers = (t: { outletPhone: string | null; delivery: { riderPhone: string | null } | null }) =>
  ({ restaurant: t.outletPhone?.trim() || null, rider: t.delivery?.riderPhone || null });
