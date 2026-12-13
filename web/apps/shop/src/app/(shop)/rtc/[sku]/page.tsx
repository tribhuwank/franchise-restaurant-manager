import { Suspense } from "react";
import CookingSteps from "./client";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><CookingSteps /></Suspense>;
}
