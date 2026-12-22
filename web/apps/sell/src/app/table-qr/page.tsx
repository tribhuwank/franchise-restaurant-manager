"use client";
import { BrandName } from "@ng/ui/brand-boot";
import QRCode from "qrcode";
import { useCallback, useEffect, useState } from "react";
import { call, SignedOut } from "@ng/ui/api";
import { PageHead } from "@ng/ui/page-head";

type Outlet = { id: number; name: string };
type Code = { tableId: number; table: string; area: string | null; url: string; active: boolean; svg?: string };
type Codes = { qrOrdering: boolean; tables: Code[] };

const withSvg = async (c: Code): Promise<Code> => ({ ...c, svg: await QRCode.toString(c.url, { type: "svg", margin: 1, errorCorrectionLevel: "M", color: { dark: "#3b1a08", light: "#ffffff" } }) });

/** Printable QR codes for each table. Guests scan one to order and pay from their phone once staff open the table. */
export default function TableQrPage() {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [outletId, setOutletId] = useState<number | null>(null);
  const [d, setD] = useState<Codes | null>(null);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => { if (!(e instanceof SignedOut)) setError(String((e as Error).message ?? e)); };

  useEffect(() => { call<Outlet[]>("/api/outlets").then(o => { setOutlets(o); setOutletId(id => id ?? o[0]?.id ?? null); }).catch(fail); }, []);
  const load = useCallback(() => {
    if (outletId === null) return;
    call<Codes>(`/api/outlets/${outletId}/table-qr`)
      .then(async x => { setD({ ...x, tables: await Promise.all(x.tables.map(withSvg)) }); setError(null); }).catch(fail);
  }, [outletId]);
  useEffect(load, [load]);

  const renew = async (c: Code) => {
    if (!window.confirm(`Make a new code for ${c.table}? The printed code on that table will stop working.`)) return;
    try {
      const fresh = await withSvg(await call<Code>(`/api/outlets/${outletId}/tables/${c.tableId}/qr`, { method: "POST" }));
      setD(x => x && { ...x, tables: x.tables.map(t => (t.tableId === c.tableId ? fresh : t)) });
    } catch (e) { fail(e); }
  };
  const toggle = (on: boolean) => call(`/api/outlets/${outletId}/qr-ordering`, { method: "PUT", body: JSON.stringify({ on }) })
    .then(() => setD(x => x && { ...x, qrOrdering: on })).catch(fail);
  const outlet = outlets.find(o => o.id === outletId);

  return (
    <>
      <div className="no-print">
        <PageHead title="Table QR codes" sub="Codes guests scan to order from their table."
          help={<>Print these and put one on each table. Guests scan it to see the menu, send orders to the kitchen, call staff and pay with a wallet.
          Orders only go through while the table is open on the till, so a copied code can&apos;t send food to an empty table.</>} />
        <div className="filters">
          <label>Outlet
            <select value={outletId ?? ""} onChange={e => setOutletId(Number(e.target.value))}>
              {outlets.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
            </select>
          </label>
          {d && <label><input type="checkbox" style={{ width: "auto", minHeight: 0 }} checked={d.qrOrdering} onChange={e => toggle(e.target.checked)} /> Guests can order from the table</label>}
          <button onClick={() => window.print()} disabled={!d}>Print codes</button>
        </div>
        {error && <p className="err" role="alert">{error}</p>}
        {d && !d.qrOrdering && <p className="err">Ordering from the table is off at this outlet. Guests who scan will be asked to order with staff.</p>}
      </div>
      {d && (
        <div className="qr-grid">
          {d.tables.filter(t => t.active).map(t => (
            <figure key={t.tableId} className="qr-card">
              <div className="qr-brand"><BrandName /> · {outlet?.name}</div>
              <div className="qr-img" dangerouslySetInnerHTML={{ __html: t.svg ?? "" }} role="img" aria-label={`QR code for ${t.table}`} />
              <figcaption><b>{t.table}</b>{t.area && <span className="muted"> · {t.area}</span>}<br />Scan to order and pay</figcaption>
              <div className="no-print qr-actions">
                <a href={t.url} target="_blank" rel="noreferrer">Open</a>
                <button onClick={() => renew(t)}>New code</button>
              </div>
            </figure>
          ))}
        </div>
      )}
    </>
  );
}
