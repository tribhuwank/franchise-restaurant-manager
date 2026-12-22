import { PermissionsAndroid, Platform } from 'react-native';
import type { BleManager as BleManagerType, Device } from 'react-native-ble-plx';
import { chunks, encode, toBase64, type Paper } from './escpos';
import { store } from './store';

/**
 * Bluetooth LE receipt printers (ESC/POS). Needs the app's development or store build: Expo Go and the web build
 * have no Bluetooth, so printing falls back to the phone's print service there.
 */
export type PrinterSettings = { id: string; name: string; paper: Paper; autoPrint: boolean; openDrawer: boolean };
export type FoundPrinter = { id: string; name: string; rssi: number | null };

const KEY = 'franchise.printer';
export const loadPrinter = () => store.get<PrinterSettings>(KEY);
export const savePrinter = (p: PrinterSettings | null) => store.set(KEY, p);

// Service ids used by most cheap thermal printers; anything else falls back to the first writable characteristic.
const KNOWN = ['000018f0-0000-1000-8000-00805f9b34fb', '49535343-fe7d-4ae5-8fa9-9fafd205e455', 'e7810a71-73ae-499d-8c15-faa9aef0c3f2'];

let manager: BleManagerType | null | undefined;
function ble(): BleManagerType | null {
  if (manager !== undefined) return manager;
  manager = null;
  if (Platform.OS === 'web') return manager;
  try {
    // eslint-disable-next-line @typescript-eslint/no-require-imports
    const { BleManager } = require('react-native-ble-plx') as typeof import('react-native-ble-plx');
    manager = new BleManager();
  } catch { /* Expo Go: no native Bluetooth module */ }
  return manager;
}

export const bluetoothAvailable = () => ble() !== null;

async function permissions() {
  if (Platform.OS !== 'android') return;
  const want = Number(Platform.Version) >= 31
    ? [PermissionsAndroid.PERMISSIONS.BLUETOOTH_SCAN, PermissionsAndroid.PERMISSIONS.BLUETOOTH_CONNECT]
    : [PermissionsAndroid.PERMISSIONS.ACCESS_FINE_LOCATION];
  const got = await PermissionsAndroid.requestMultiple(want);
  if (want.some(p => got[p] !== PermissionsAndroid.RESULTS.GRANTED)) throw new Error('Allow Bluetooth for this app in Settings to use a receipt printer.');
}

async function poweredOn(m: BleManagerType) {
  const state = await m.state();
  if (state !== 'PoweredOn') throw new Error('Turn Bluetooth on to use the receipt printer.');
}

/** Looks for printers nearby for a few seconds. Calls back with each new one found. */
export async function scan(onFound: (p: FoundPrinter) => void, seconds = 8): Promise<void> {
  const m = ble();
  if (!m) throw new Error('Bluetooth printing needs the installed app, not Expo Go or the browser.');
  await permissions();
  await poweredOn(m);
  const seen = new Set<string>();
  await new Promise<void>((resolve, reject) => {
    const stop = setTimeout(() => { m.stopDeviceScan(); resolve(); }, seconds * 1000);
    m.startDeviceScan(null, { allowDuplicates: false }, (error, d) => {
      if (error) { clearTimeout(stop); m.stopDeviceScan(); reject(new Error(error.message)); return; }
      const name = d?.name ?? d?.localName;
      if (d && name && !seen.has(d.id)) { seen.add(d.id); onFound({ id: d.id, name, rssi: d.rssi }); }
    });
  });
}

async function connect(m: BleManagerType, id: string): Promise<{ device: Device; service: string; characteristic: string; withResponse: boolean; size: number }> {
  let device = (await m.isDeviceConnected(id)) ? (await m.devices([id]))[0] : await m.connectToDevice(id, { timeout: 8000 });
  device = await device.discoverAllServicesAndCharacteristics();
  let size = 20;
  if (Platform.OS === 'android') {
    try { device = await device.requestMTU(185); size = Math.max(20, (device.mtu ?? 23) - 3); } catch { /* keep 20 */ }
  } else size = 180; // iOS negotiates the MTU itself; 180 is safe for writes without response
  const services = await device.services();
  services.sort((a, b) => Number(!KNOWN.includes(a.uuid.toLowerCase())) - Number(!KNOWN.includes(b.uuid.toLowerCase())));
  for (const s of services) {
    for (const ch of await s.characteristics()) {
      if (ch.isWritableWithoutResponse || ch.isWritableWithResponse)
        return { device, service: s.uuid, characteristic: ch.uuid, withResponse: !ch.isWritableWithoutResponse, size };
    }
  }
  throw new Error("This device doesn't take print jobs. Pick your receipt printer.");
}

/** Sends text the API laid out to the saved Bluetooth printer. */
export async function printToBluetooth(p: PrinterSettings, text: string, openDrawer = false, qr?: string | null) {
  const m = ble();
  if (!m) throw new Error('Bluetooth printing needs the installed app.');
  await permissions();
  await poweredOn(m);
  let link;
  try { link = await connect(m, p.id); }
  catch (e) { throw new Error(`${p.name} didn't answer. Check it's on, has paper and is near this phone. (${e instanceof Error ? e.message : e})`); }
  const data = encode({ text, qr: qr ?? undefined, paper: p.paper, openDrawer: openDrawer && p.openDrawer });
  for (const part of chunks(data, link.size)) {
    const b64 = toBase64(part);
    if (link.withResponse) await link.device.writeCharacteristicWithResponseForService(link.service, link.characteristic, b64);
    else {
      await link.device.writeCharacteristicWithoutResponseForService(link.service, link.characteristic, b64);
      await new Promise(r => setTimeout(r, 15)); // let small printer buffers keep up
    }
  }
}
