import { Suspense } from "react";
import HotelBookingPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><HotelBookingPage /></Suspense>;
}
