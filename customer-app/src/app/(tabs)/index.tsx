import { Pressable, StyleSheet, View } from 'react-native';
import { router } from 'expo-router';
import { Icon, type IconName } from '@/components/icon';
import { Text } from '@/components/text';
import { Card, H2, Loading, Mute, Page, Retry } from '@/components/ui';
import { shop, type OutletSummary } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { openSite } from '@/lib/open-site';
import { useHas } from '@/lib/parts';
import { useSession } from '@/lib/session';
import { fonts, radius, useColors } from '@/lib/theme';
import { useLoad } from '@/lib/use-load';

const LINKS: { path: string; label: string; icon: IconName; need?: string }[] = [
  { path: '/book', label: 'Book a table', icon: 'CalendarDays' },
  { path: '/gifts', label: 'Buy a gift card', icon: 'Gift', need: 'Regulars' },
  { path: '/catering', label: 'Catering', icon: 'Soup', need: 'Online' },
  { path: '/help', label: 'Something not right?', icon: 'LifeBuoy' },
];
const COUNTRIES = [['NP', 'Nepal'], ['IN', 'India']] as const;
const getOutlets = () => shop<OutletSummary[]>('/outlets');

/** Choose the restaurant to order from. */
export default function Home() {
  const c = useColors();
  const { t } = useT();
  const { account } = useSession();
  const has = useHas();
  const { data: outlets, error, load } = useLoad(getOutlets);
  // A signed-in customer's own country comes first.
  const countries = account?.countryCode === 'IN' ? [...COUNTRIES].reverse() : COUNTRIES;
  return (
    <Page title={account ? t('Namaste, {name}', { name: account.name.split(' ')[0] }) : t('Order for delivery or pickup')} onRefresh={load}>
      <Mute>{t('Dhiro, marshi, kodo, phapar and dal bhat, cooked fresh. Pick your nearest Nepali Grains.')}</Mute>
      {!outlets && (error ? <Retry error={error} onRetry={load} /> : <Loading />)}
      {outlets && countries.filter(([code]) => outlets.some(o => o.countryCode === code)).map(([code, name]) => (
        <View key={code} style={{ gap: 10 }}>
          <H2>{t(name)}</H2>
          {outlets.filter(o => o.countryCode === code).map(o => (
            <Card key={o.id} onPress={() => router.push({ pathname: '/outlet/[id]', params: { id: String(o.id) } })}
              label={`${o.name}, ${o.city}. ${o.open ? t('Open for orders') : t('Not taking orders')}`}>
              <View style={s.outlet}>
                <View style={[s.badge, { backgroundColor: c.tint }]}><Icon name="UtensilsCrossed" color={c.deep} /></View>
                <View style={{ flex: 1 }}>
                  <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{o.name}</Text>
                  <Mute small>{o.address ?? o.city}</Mute>
                  {o.orderHours && <Mute small>{t('Online orders {from} to {to}', { from: o.orderHours.slice(0, 5), to: o.orderHours.slice(6) })}</Mute>}
                  <Text style={{ color: o.open ? c.ok : c.mute, fontFamily: fonts.semi, fontSize: 13 }}>{o.open ? t('Open for orders') : t('Not taking orders')}</Text>
                </View>
                <Icon name="ChevronRight" color={c.mute} />
              </View>
            </Card>
          ))}
        </View>
      ))}
      <H2>{t('More from Nepali Grains')}</H2>
      <View style={s.links}>
        {LINKS.filter(l => !l.need || has(l.need)).map(l => (
          <Pressable key={l.path} onPress={() => openSite(l.path)} accessibilityRole="link" style={({ pressed }) => [s.link, { backgroundColor: c.card, borderColor: c.line, opacity: pressed ? 0.75 : 1 }]}>
            <Icon name={l.icon} color={c.red} />
            <Text style={{ color: c.ink, fontFamily: fonts.semi, flex: 1 }}>{t(l.label)}</Text>
          </Pressable>
        ))}
      </View>
    </Page>
  );
}

const s = StyleSheet.create({
  outlet: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  badge: { width: 48, height: 48, borderRadius: 14, alignItems: 'center', justifyContent: 'center' },
  links: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  link: { flexGrow: 1, flexBasis: '46%', minHeight: 60, flexDirection: 'row', alignItems: 'center', gap: 10, padding: 12, borderWidth: 1, borderRadius: radius.card },
});
