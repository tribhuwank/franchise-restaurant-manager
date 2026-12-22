"use client";
import { useEffect } from "react";

/**
 * On phones the styles show each table row as a small card, with the column's name above each value (design.css).
 * This copies the column names from the table's head onto its cells, so pages can keep writing ordinary tables.
 * Tables of up to three columns stay as they are. Add className="wide" to a table that must stay a grid (a matrix or calendar): it scrolls sideways instead.
 */
export function labelTable(table: HTMLTableElement) {
  if (table.classList.contains("wide") || table.classList.contains("matrix")) return;
  const heads = Array.from(table.tHead?.rows[0]?.cells ?? []);
  // Up to three short columns fit a phone as they are (a ledger, a price list).
  if (heads.length <= 3) { delete table.dataset.cards; return; }
  const names = heads.flatMap(h => Array.from({ length: h.colSpan }, () => h.textContent?.trim() ?? ""));
  for (const row of [...Array.from(table.tBodies).flatMap(b => Array.from(b.rows)), ...Array.from(table.tFoot?.rows ?? [])]) {
    let at = 0;
    for (const cell of Array.from(row.cells)) {
      const name = cell.colSpan > 1 ? "" : names[at] ?? "";
      if (cell.dataset.label !== name) cell.dataset.label = name;
      at += cell.colSpan;
    }
  }
  if (!table.dataset.cards) table.dataset.cards = "";
}

/** Keeps every table on the page labelled as data loads and pages change. */
export function useTableCards() {
  useEffect(() => {
    let frame = 0;
    const run = () => { frame = 0; document.querySelectorAll("table").forEach(labelTable); };
    const queue = () => { if (!frame) frame = requestAnimationFrame(run); };
    run();
    const seen = new MutationObserver(queue);
    seen.observe(document.body, { childList: true, subtree: true, characterData: true });
    return () => { seen.disconnect(); cancelAnimationFrame(frame); };
  }, []);
}
