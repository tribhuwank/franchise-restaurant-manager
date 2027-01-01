"use client";
import { useAccount } from "./gate";
import { useOutlets, type OutletInfo } from "./outlets";
import type { Part } from "./part-pages";

/** The outlet the signed-in person works at, and whether they run it (their team signs in here too). The server only ever answers for this outlet. */
export function useOutletScope() {
  const account = useAccount();
  const outletId = account?.user.outletId ?? null;
  const { outlets } = useOutlets();
  const outlet: OutletInfo | undefined = outlets?.find(o => o.id === outletId);
  const role = account?.user.role;
  /** Whether the restaurant has a part. No until the server has said, so nothing is shown or asked for in vain. */
  const has = (part: Part) => !!outlet && !outlet.off?.includes(part);
  return { has, role, manager: role === "Manager", unlinked: !!account && !outletId, outletId, outlet };
}

/** A page's heading on the outlet site. */
export function OutletPicker({ scope, title }: { scope: ReturnType<typeof useOutletScope>; title?: string }) {
  return <h1>{title ?? scope.outlet?.name ?? "Your outlet"}</h1>;
}
