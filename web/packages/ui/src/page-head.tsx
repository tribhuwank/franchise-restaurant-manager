import type { ReactNode } from "react";

/** The top of every page: its name, one short line, and the page's main buttons. Longer explanations go in `help`, folded away until asked for. */
export function PageHead({ title, sub, help, children }: { title: ReactNode; sub?: ReactNode; help?: ReactNode; children?: ReactNode }) {
  return (
    <div className="o-head">
      <div className="o-head-text">
        <h1>{title}</h1>
        {sub && <p className="sub">{sub}</p>}
        {help && <details className="o-help"><summary>How this works</summary><p>{help}</p></details>}
      </div>
      {children && <div className="o-head-actions">{children}</div>}
    </div>
  );
}
