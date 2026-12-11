import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, type Outlet } from './api';
import { useSession } from './session';

type Ctx = { outlets: Outlet[]; outlet: Outlet | null; select: (id: number) => void; error: string | null; reload: () => void };
const OutletContext = createContext<Ctx | null>(null);

/** The outlet this device works for: the signed-in person's own outlet, or any outlet for head office. */
export function OutletProvider({ children }: { children: ReactNode }) {
  const [outlets, setOutlets] = useState<Outlet[]>([]);
  const [id, setId] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { user } = useSession();
  const reload = useCallback(() => {
    setError(null);
    setOutlets([]);
    setId(null);
    if (!user) return;
    api.outlets()
      .then(list => { setOutlets(list); setId(user.outletId ?? list[0]?.id ?? null); })
      .catch(e => setError(e instanceof Error ? e.message : String(e)));
  }, [user]);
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
