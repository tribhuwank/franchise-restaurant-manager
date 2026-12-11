import * as Print from 'expo-print';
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
export async function printText(text: string, opts?: { openDrawer?: boolean }) {
  const printer = await loadPrinter();
  if (printer) return printToBluetooth(printer, text, opts?.openDrawer);
  await printWithSystem(text);
}

async function printWithSystem(text: string) {
  const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
    @page { size: 80mm auto; margin: 4mm; }
    body { margin: 0; }
    pre { font: 11px/1.35 'Courier New', monospace; white-space: pre; margin: 0; }
  </style></head><body><pre>${esc(text)}</pre></body></html>`;
  await Print.printAsync({ html });
}
