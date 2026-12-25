import { useCallback, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { router, useLocalSearchParams } from 'expo-router';
import { Image } from 'expo-image';
import { Text } from '@/components/text';
import { Btn, Card, Choice, Chips, Loading, Mute, Page, Problem, Qty, Retry } from '@/components/ui';
import { API_URL, shop, type Outlet } from '@/lib/api';
import { addToBasket, useBasket } from '@/lib/basket';
import { rupees } from '@/lib/checkout';
import { useT } from '@/lib/i18n';
import { fonts, useColors } from '@/lib/theme';
import { useLoad } from '@/lib/use-load';

/** One restaurant's menu. */
export default function Menu() {
  const c = useColors();
  const { t } = useT();
  const id = Number(useLocalSearchParams<{ id: string }>().id);
  const { data: outlet, error, load } = useLoad(useCallback(() => shop<Outlet>(`/outlets/${id}`), [id]));
  const basket = useBasket(id);
  const [picked, setPicked] = useState<string | null>(null);
  if (!outlet) return <Page back title={t('Menu')}>{error ? <Retry error={error} onRetry={load} /> : <Loading />}</Page>;

  const money = (n: number) => rupees(n, outlet.currency);
  const cats = [...new Set(outlet.menu.map(m => m.category))];
  const cat = picked && cats.includes(picked) ? picked : cats[0];
  const shown = outlet.menu.filter(m => m.category === cat);
  const photos = shown.filter(m => m.photoUrl);
  const stock = photos.filter(m => m.photoIsSample).length;
  const chosen = outlet.menu.filter(m => basket[m.id]);
  const count = chosen.reduce((n, m) => n + basket[m.id], 0);
  const tax = { rate: Math.round(outlet.taxRate * 1000) / 10, tax: outlet.taxName };
  return (
    <Page back title={outlet.name} sub={outlet.address ?? outlet.city} onRefresh={load}
      footer={count > 0 && <Btn primary label={`${count === 1 ? t('1 item') : t('{n} items', { n: count })} · ${t('Checkout')}`} end={money(chosen.reduce((n, m) => n + m.price * basket[m.id], 0))}
        onPress={() => router.push({ pathname: '/checkout/[id]', params: { id: String(id) } })} />}>
      {!outlet.open && <Problem>{t("This restaurant isn't taking online orders right now. You can still look at the menu.")}</Problem>}
      <Chips>{cats.map(x => <Choice key={x} label={x} on={x === cat} onPress={() => setPicked(x)} />)}</Chips>
      {stock > 0 && <Mute small>{stock === photos.length ? t('Photos are for illustration. Your dish may look different.') : t('Some photos are for illustration. Your dish may look different.')}</Mute>}
      {shown.map(m => (
        <Card key={m.id}>
          <View style={s.dish}>
            {m.photoUrl && <Image source={{ uri: API_URL + m.photoUrl }} style={s.photo} contentFit="cover" transition={150} accessible={false} />}
            <View style={{ flex: 1, gap: 2 }}>
              <Text style={{ color: c.ink, fontFamily: fonts.semi, fontSize: 16 }}>{m.name}</Text>
              <Text style={{ color: c.deep, fontFamily: fonts.semi }}>{money(m.price)}</Text>
            </View>
            {basket[m.id] ? <Qty name={m.name} count={basket[m.id]} onChange={by => addToBasket(id, m.id, by)} />
              : <Btn small label={t('Add')} onPress={() => addToBasket(id, m.id, 1)} />}
          </View>
        </Card>
      ))}
      <Mute small>{outlet.taxMode === 'Inclusive' ? t('Prices include {rate}% {tax}. No service charge.', tax) : t('{rate}% {tax} is added at checkout.', tax)}</Mute>
    </Page>
  );
}

const s = StyleSheet.create({
  dish: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 44 },
  photo: { width: 76, height: 76, borderRadius: 12 },
});
