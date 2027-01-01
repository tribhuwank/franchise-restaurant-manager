import { useEffect, useState } from 'react';
import { shop } from './api';

let last: string[] | null = null;
/** Whether the restaurant offers a part (the server's Hosting/Parts.cs). No until the server has said, so nothing flashes up; yes if it can't be asked. */
export function useHas(): (part: string) => boolean {
  const [off, setOff] = useState(last);
  useEffect(() => { shop<{ off?: string[] }>('/about').then(a => setOff(last = a.off ?? []), () => setOff(o => o ?? [])); }, []);
  return part => off !== null && !off.includes(part);
}
