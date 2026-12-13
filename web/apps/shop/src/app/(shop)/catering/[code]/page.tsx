import { Suspense } from "react";
import CateringQuote from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><CateringQuote /></Suspense>;
}
