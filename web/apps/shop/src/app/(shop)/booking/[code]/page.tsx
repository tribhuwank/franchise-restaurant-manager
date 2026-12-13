import { Suspense } from "react";
import BookingPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><BookingPage /></Suspense>;
}
