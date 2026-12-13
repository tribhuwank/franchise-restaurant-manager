import { Suspense } from "react";
import GiftPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><GiftPage /></Suspense>;
}
