import { Platform } from 'react-native';
import * as Network from 'expo-network';

/**
 * Raw TCP on the outlet's Wi-Fi, through react-native-tcp-socket (MIT). It's a native module, so it works in the
 * EAS app build (like the Bluetooth printer) but not on the web or in Expo Go: there the kitchen falls back to the server only.
 */
type Tcp = typeof import('react-native-tcp-socket').default;
let tcp: Tcp | null = null;
if (Platform.OS !== 'web') {
  try { tcp = require('react-native-tcp-socket').default as Tcp; } catch { tcp = null; }
}

export const localLinkAvailable = () => tcp !== null;

/** This device's address on the Wi-Fi, or null on mobile data or when it can't tell. */
export async function wifiAddress(): Promise<string | null> {
  try {
    const state = await Network.getNetworkStateAsync();
    if (state.type !== Network.NetworkStateType.WIFI && state.type !== Network.NetworkStateType.ETHERNET) return null;
    const ip = await Network.getIpAddressAsync();
    return ip && ip !== '0.0.0.0' ? ip : null;
  } catch { return null; }
}

/** Listens for tickets. Each connection sends one line and gets one line back. Returns a stop function. */
export function listen(port: number, onLine: (line: string) => string, onError: (e: Error) => void): () => void {
  if (!tcp) return () => {};
  const server = tcp.createServer(socket => {
    let buf = '';
    socket.setEncoding('utf8');
    socket.setTimeout(5000, () => socket.destroy());
    socket.on('data', chunk => {
      buf += typeof chunk === 'string' ? chunk : chunk.toString();
      if (buf.length > 20_000) { socket.destroy(); return; }
      const nl = buf.indexOf('\n');
      if (nl < 0) return;
      const reply = onLine(buf.slice(0, nl));
      socket.write(reply + '\n', 'utf8', () => socket.end());
    });
    socket.on('error', () => socket.destroy());
  });
  server.on('error', e => onError(e as Error));
  server.listen({ port, host: '0.0.0.0', reuseAddress: true });
  return () => { try { server.close(); } catch { /* already closed */ } };
}

/** Sends one line to the kitchen tablet and waits for its answer. */
export function sendLine(address: string, line: string, timeoutMs = 4000): Promise<string> {
  const t = tcp;
  if (!t) return Promise.reject(new Error('Local link needs the app build.'));
  const [host, port] = address.split(':');
  return new Promise((resolve, reject) => {
    let buf = '';
    let done = false;
    const finish = (err: Error | null, value?: string) => {
      if (done) return;
      done = true;
      clearTimeout(timer);
      try { socket.destroy(); } catch { /* closed */ }
      if (err) reject(err); else resolve(value ?? '');
    };
    const socket = t.createConnection({ host, port: Number(port) }, () => socket.write(line, 'utf8'));
    const timer = setTimeout(() => finish(new Error('The kitchen tablet did not answer.')), timeoutMs);
    socket.setEncoding('utf8');
    socket.on('data', chunk => {
      buf += typeof chunk === 'string' ? chunk : chunk.toString();
      const nl = buf.indexOf('\n');
      if (nl >= 0) finish(null, buf.slice(0, nl));
    });
    socket.on('error', e => finish(e as Error));
    socket.on('close', () => finish(new Error('The kitchen tablet closed the connection.')));
  });
}
