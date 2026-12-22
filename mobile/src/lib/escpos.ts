/**
 * ESC/POS commands for thermal receipt printers. Pure functions with no imports, so they run and test anywhere.
 * The API lays receipts out 42 characters wide. 80 mm printers fit that in font A; 58 mm printers fit it in the
 * smaller font B (384 dots / 9 dots a character).
 */
export type Paper = 58 | 80;
export type PrintJob = { text: string; paper: Paper; cut?: boolean; openDrawer?: boolean;
  /** Printed as a QR code, centred under the text. */
  qr?: string };

const ESC = 0x1b, GS = 0x1d, LF = 0x0a;

// Printers start in code page 437, which has no rupee sign or Devanagari. Swap the common ones for plain text.
const SWAP: Record<string, string> = { '₹': 'Rs', '–': '-', '—': '-', '‘': "'", '’': "'", '“': '"', '”': '"', '…': '...', '×': 'x', '•': '*', ' ': ' ' };

export function toPrintable(text: string): string {
  let out = '';
  for (const ch of text.replace(/\r\n?/g, '\n')) {
    if (SWAP[ch] !== undefined) out += SWAP[ch];
    else { const c = ch.codePointAt(0)!; out += c === 10 || (c >= 32 && c < 127) ? ch : '?'; }
  }
  return out;
}

/** The printer's own QR command (GS ( k): model 2, dot size, error correction M, store the data, print it. */
function qrCode(value: string, dots: number): number[] {
  const data = [...new TextEncoder().encode(value)];
  const fn = (n: number, ...rest: number[]) => [GS, 0x28, 0x6b, (rest.length + 2) & 255, (rest.length + 2) >> 8, 49, n, ...rest];
  return [...fn(65, 50, 0), ...fn(67, dots), ...fn(69, 49), ...fn(80, 48, ...data), ...fn(81, 48)];
}

export function encode(job: PrintJob): Uint8Array {
  const bytes: number[] = [
    ESC, 0x40,                          // initialise
    ESC, 0x74, 0,                       // code page 437
    ESC, 0x4d, job.paper === 58 ? 1 : 0, // font B on 58 mm, font A on 80 mm
    ESC, 0x61, 0,                       // left aligned; the text is already laid out
  ];
  const text = toPrintable(job.text).replace(/\n+$/, '');
  for (let i = 0; i < text.length; i++) bytes.push(text.charCodeAt(i));
  bytes.push(LF);
  if (job.qr) bytes.push(ESC, 0x61, 1, ...qrCode(job.qr, job.paper === 58 ? 4 : 5), LF, ESC, 0x61, 0);
  bytes.push(ESC, 0x64, 4);             // feed 4 lines so the cut clears the text
  if (job.cut !== false) bytes.push(GS, 0x56, 66, 0); // partial cut
  if (job.openDrawer) bytes.push(ESC, 0x70, 0, 25, 250); // pulse drawer pin 2
  return Uint8Array.from(bytes);
}

/** Splits data into pieces small enough for one Bluetooth LE write. */
export function chunks(data: Uint8Array, size: number): Uint8Array[] {
  const out: Uint8Array[] = [];
  for (let i = 0; i < data.length; i += size) out.push(data.subarray(i, i + size));
  return out;
}

const B64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
/** Base64, which is how the Bluetooth library takes bytes. */
export function toBase64(data: Uint8Array): string {
  let s = '';
  for (let i = 0; i < data.length; i += 3) {
    const [a, b, c] = [data[i], data[i + 1], data[i + 2]];
    const n = (a << 16) | ((b ?? 0) << 8) | (c ?? 0);
    s += B64[(n >> 18) & 63] + B64[(n >> 12) & 63] + (b === undefined ? '=' : B64[(n >> 6) & 63]) + (c === undefined ? '=' : B64[n & 63]);
  }
  return s;
}
