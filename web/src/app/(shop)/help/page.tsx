import { Suspense } from "react";
import HelpForm from "./form";

export default function Page() {
  return <Suspense fallback={<p className="muted">Loading…</p>}><HelpForm /></Suspense>;
}
