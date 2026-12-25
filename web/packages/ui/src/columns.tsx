"use client";
import { useState } from "react";

export type Column = { key: string; label: string; value: number; tip: string };

/**
 * One-series column chart: thin columns with a 2px gap, rounded tops on the baseline, recessive grid, and a tooltip on
 * hover or keyboard focus. Only some x labels are shown so they never collide. Pair it with a table of the same numbers.
 */
export function Columns({ data, format, height = 220, title }: { data: Column[]; format: (n: number) => string; height?: number; title: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const max = niceMax(Math.max(...data.map(d => d.value), 0));
  const ticks = [0.5, 1].map(f => max * f);
  const every = Math.max(1, Math.ceil(data.length / 6));
  return (
    <figure className="chart chartwrap" aria-label={title}>
      <div className="cols" style={{ height }} onMouseLeave={() => setHover(null)}>
        {max > 0 && ticks.map(t => <div key={t} className="grid" style={{ bottom: `${(t / max) * 100}%` }}><span>{format(t)}</span></div>)}
        {data.map((d, i) => (
          <div key={d.key} className="col" tabIndex={0} role="img" aria-label={d.tip} onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} onBlur={() => setHover(null)}>
            <i style={{ height: max ? `${(Math.max(d.value, 0) / max) * 100}%` : 0 }} />
          </div>
        ))}
        {hover !== null && data[hover] && (
          <div className="tip" style={{ left: `${Math.min(85, Math.max(15, ((hover + 0.5) / data.length) * 100))}%`, top: 4 }}>{data[hover].tip}</div>
        )}
      </div>
      <div className="xlabels" aria-hidden>
        {data.map((d, i) => <span key={d.key}>{i % every === 0 ? d.label : ""}</span>)}
      </div>
    </figure>
  );
}

function niceMax(v: number) {
  if (v <= 0) return 0;
  const p = 10 ** Math.floor(Math.log10(v));
  return [1, 2, 2.5, 5, 10].map(m => m * p).find(n => n >= v)!;
}
