import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, type Outlet } from './api';

type Ctx = { outlets: Outlet[]; outlet: Outlet | null; select: (id: number) => void; error: string | null; reload: () => void };
const OutletContext = createContext<Ctx | null>(null);

/** Holds the outlet this device works for. Later this comes from the signed-in user's role. */
export function OutletProvider({ children }: { children: ReactNode }) {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [id, setId] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(() => {
    setError(null);
    api.outlets()
      .then(list => { setOutlets(list); setId(cur => cur ?? list[0]?.id ?? null); })
      .catch(e => setError(e instanceof Error ? e.message : String(e)));
  }, []);
  useEffect(reload, [reload]);

  return (
    <OutletContext.Provider value={{ outlets, outlet: outlets.find(o => o.id === id) ?? null, select: setId, error, reload }}>
      {children}
    </OutletContext.Provider>
  );
}

export function useOutlet() {
  const ctx = useContext(OutletContext);
  if (!ctx) throw new Error('useOutlet must be used inside OutletProvider');
  return ctx;
}
