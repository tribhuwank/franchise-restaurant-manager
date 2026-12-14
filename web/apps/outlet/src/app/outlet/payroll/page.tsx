"use client";
import { OutletPicker, useOutletScope } from "@ng/ui/outlet-scope";
import { OutletPayroll } from "./outlet-payroll";

/** The outlet's monthly payroll. */
export default function PayrollPage() {
  const scope = useOutletScope();
  return (
    <div className="dash fo op">
      <div className="dash-head"><div>
        <OutletPicker scope={scope} title="Payroll" />
        <p className="sub">Work out each month from clock-ins, add bonuses and advances, make it final and mark everyone paid. Final months go into your accounts.</p>
      </div></div>
      {scope.outletId && <OutletPayroll outletId={scope.outletId} />}
    </div>
  );
}
