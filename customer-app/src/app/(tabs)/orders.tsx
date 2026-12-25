import { useCallback } from 'react';
import { router } from 'expo-router';
import { Text } from '@/components/text';
import { Btn, Card, Chips, Loading, Mute, Page, Retry, Row, Stars } from '@/components/ui';
import { ApiError, shop, type PastOrder, type Track } from '@/lib/api';
import { setBasket } from '@/lib/basket';
import { basketFrom, rupees } from '@/lib/checkout';
import { dateLocale, useT } from '@/lib/i18n';
import { guestOrders, useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';
import { useLoad } from '@/lib/use-load';

const STATUS: Record<string, string> = { AwaitingPayment: 'Waiting for payment', New: 'Received', Preparing: 'Cooking', Ready: 'Ready', Served: 'Done', Cancelled: 'Cancelled' };

/** Orders this phone placed without an account. One the server no longer knows is left out. */
async function fromThisPhone(): Promise<PastOrder[]> {
  const found = await Promise.all((await guestOrders.get()).map(code => shop<Track>(`/track/${code}`).catch(e => {
    if (e instanceof ApiError && e.status === 404) return null;
    throw e;
  })));
  return found.filter(t => t !== null).map(t => ({ ...t, food: t.rating?.food ?? null, delivered: t.delivery?.status === 'Delivered' }));
}

export default function Orders() {
  const { t } = useT();
  const { account } = useSession();
  if (account === undefined) return <Page title={t('Your orders')}><Loading /></Page>;
  return <List key={account?.id ?? 'guest'} signedIn={account !== null} />;
}

function List({ signedIn }: { signedIn: boolean }) {
  const c = useColors();
  const { t, lang } = useT();
  const { data: orders, error, load } = useLoad(useCallback(() => (signedIn ? shop<PastOrder[]>('/account/orders') : fromThisPhone()), [signedIn]));
  function again(o: PastOrder) {
    setBasket(o.outletId, basketFrom(o.lines));
    router.push({ pathname: '/outlet/[id]', params: { id: String(o.outletId) } });
  }
  return (
    <Page title={t('Your orders')} onRefresh={load}>
      {!orders && (error ? <Retry error={error} onRetry={load} /> : <Loading />)}
      {orders?.length === 0 && <><Mute>{t('No orders yet.')}</Mute><Btn primary label={t('Order now')} onPress={() => router.navigate('/')} /></>}
      {orders?.map(o => {
        const over = o.delivered || o.status === 'Served' && o.type === 'Pickup' || o.status === 'Cancelled';
        return (
          <Card key={o.code}>
            <Row strong label={`${o.outletName} · #${o.number}`} value={rupees(o.total, o.currency)} />
            <Mute small>{new Date(o.createdAt).toLocaleDateString(dateLocale(lang), { day: 'numeric', month: 'short' })} · {t(o.type)} · {o.delivered ? t('Delivered') : t(o.status === 'Served' && !over ? 'On the way' : STATUS[o.status] ?? o.status)}</Mute>
            <Text style={{ color: c.ink }}>{o.lines.map(l => `${l.quantity} × ${l.name}`).join(', ')}</Text>
            {o.food !== null && <Stars value={o.food} label={t('The food')} />}
            <Chips>
              <Btn small primary={!over} label={over ? t('Details') : t('Track')} onPress={() => router.push({ pathname: '/track/[code]', params: { code: o.code } })} />
              <Btn small label={t('Order again')} onPress={() => again(o)} />
            </Chips>
          </Card>
        );
      })}
      {!signedIn && orders && <Mute small>{t('These are the orders placed on this phone. Sign in to keep them all in one place.')}</Mute>}
    </Page>
  );
}
