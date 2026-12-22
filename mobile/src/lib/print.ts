import * as Print from 'expo-print';
import { create } from 'qrcode';
import { api } from './api';
import { loadPrinter, printToBluetooth } from './printer';

const esc = (s: string) => s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!));

/** Prints an order's receipt on the Bluetooth printer, or through the phone's print service (AirPrint, Android printing). */
export async function printReceipt(outletId: number, orderId: number, opts?: { openDrawer?: boolean }) {
  const r = await api.receipt(outletId, orderId);
  await printText(r.text, opts);
}

/**
 * Prints text the API has already laid out 42 characters wide (receipt, tax invoice, refund slip). Goes to the
 * Bluetooth receipt printer when one is set up, otherwise through the phone's print service.
 */
export async function printText(text: string, opts?: { openDrawer?: boolean; qr?: string | null }) {
  const printer = await loadPrinter();
  if (printer) return printToBluetooth(printer, text, opts?.openDrawer, opts?.qr);
  await printWithSystem(text, opts?.qr);
}

/** A QR code as an SVG picture, for the phone's print service. */
function qrSvg(value: string) {
  const { size, data } = create(value, { errorCorrectionLevel: 'M' }).modules;
  let path = '';
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) if (data[y * size + x]) path += `M${x} ${y}h1v1h-1z`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -2 ${size + 4} ${size + 4}" style="display:block;width:32mm;margin:3mm auto 0"><path d="${path}"/></svg>`;
}

async function printWithSystem(text: string, qr?: string | null) {
  const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
    @page { size: 80mm auto; margin: 4mm; }
    body { margin: 0; }
    pre { font: 11px/1.35 'Courier New', monospace; white-space: pre; margin: 0; }
  </style></head><body><pre>${esc(text)}</pre>${qr ? qrSvg(qr) : ''}</body></html>`;
  await Print.printAsync({ html });
}
