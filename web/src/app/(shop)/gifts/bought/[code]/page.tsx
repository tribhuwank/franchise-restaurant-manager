import { Suspense } from "react";
import GiftBought from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><GiftBought /></Suspense>;
}
