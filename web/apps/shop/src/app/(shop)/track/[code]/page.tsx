import { Suspense } from "react";
import TrackPage from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><TrackPage /></Suspense>;
}
