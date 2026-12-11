import * as Print from 'expo-print';
import { api } from './api';

const esc = (s: string) => s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!));

/**
 * Prints an order's receipt through the phone's print service (AirPrint on iPhone, the Android print
 * service on Android), sized for 80 mm receipt paper. The API lays the receipt out 42 characters wide.
 * Direct Bluetooth thermal printers need a native printer library and a development build; that comes later.
 */
export async function printReceipt(outletId: number, orderId: number) {
  const r = await api.receipt(outletId, orderId);
  await printText(r.text);
}

/** Prints text the API has already laid out 42 characters wide, such as a tax invoice. */
export async function printText(text: string) {
  const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
    @page { size: 80mm auto; margin: 4mm; }
    body { margin: 0; }
    pre { font: 11px/1.35 'Courier New', monospace; white-space: pre; margin: 0; }
  </style></head><body><pre>${esc(text)}</pre></body></html>`;
  await Print.printAsync({ html });
}
