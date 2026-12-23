import { Suspense } from "react";
import HotelPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><HotelPage /></Suspense>;
}
