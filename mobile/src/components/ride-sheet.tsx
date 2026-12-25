import { useState } from 'react';
import { Alert, Linking, Modal, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { DropMap, type Pin } from '@/components/drop-map';
import { Btn, SheetHead } from '@/components/screen';
import { Text } from '@/components/text';
import { money, type Delivery } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { directionsUrl, roadKm, type Point } from '@/lib/map';
import { fonts, radius, useColors } from '@/lib/theme';

/** The delivery a rider is on: the map, the customer, the dishes and the cash, with directions, a call and the ways to finish it. */
export function RideSheet({ job, here, city, checking, onClose, onDelivered, onFailed }: {
  job: Delivery; here: Point | null; city: string; checking: boolean; onClose: () => void; onDelivered: () => void; onFailed: () => void;
}) {
  const c = useColors();
  const { t } = useT();
  // One solid button at a time: directions first, then Delivered once they have set off.
  const [going, setGoing] = useState(false);
  const drop = job.latitude !== null && job.longitude !== null ? { lat: job.latitude, lng: job.longitude } : null;
  const pins: Pin[] = [
    ...(drop ? [{ ...drop, icon: '🏠', label: t('Customer') }] : []),
    ...(here ? [{ ...here, icon: '🛵', label: t('You') }] : []),
  ];
  const left = job.promisedMinutes - Math.floor((Date.now() - Date.parse(job.createdAt)) / 60_000);
  const open = (url: string) => Linking.openURL(url).catch(() => Alert.alert(t('Not done'), t('No app on this phone can open that.')));
  return (
    <Modal animationType="slide" onRequestClose={onClose}>
      <SafeAreaView edges={['top', 'bottom']} style={{ flex: 1, backgroundColor: c.page }}>
        <View style={s.head}><SheetHead title={`#${job.orderNumber} · ${t('On the way')}`} onClose={onClose} /></View>
        {pins.length > 0 && <DropMap pins={pins} />}
        <ScrollView contentContainerStyle={s.body}>
          {!drop && <Text style={{ color: c.mute }}>{t("The customer didn't share a map pin. Directions look up the written address, so call them if it isn't clear.")}</Text>}
          <View style={s.facts}>
            <View style={[s.fact, { backgroundColor: c.card, borderColor: c.line }]}>
              <Text style={{ color: c.mute }}>{t('Time left')}</Text>
              <Text style={[s.big, { color: left < 0 ? c.bad : c.ink }]}>{left < 0 ? t('{n} min late', { n: -left }) : t('{n} min', { n: left })}</Text>
            </View>
            {drop && here && <View style={[s.fact, { backgroundColor: c.card, borderColor: c.line }]}>
              <Text style={{ color: c.mute }}>{t('Distance')}</Text>
              <Text style={[s.big, { color: c.ink }]}>{t('about {n} km', { n: roadKm(here, drop).toFixed(1) })}</Text>
            </View>}
          </View>
          <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
            {job.customerName && <Text style={[s.big, { color: c.ink }]}>{job.customerName}</Text>}
            <Text style={{ color: c.ink, fontSize: 17 }} selectable>{job.address}{job.zone ? ` · ${job.zone}` : ''}</Text>
            {job.note && <Text style={{ color: c.mute }}>{t('Note')}: {job.note}</Text>}
            <View style={{ marginTop: 8 }}><Btn label={`📞 ${t('Call')} ${job.phone}`} onPress={() => open(`tel:${job.phone}`)} /></View>
          </View>
          <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
            <Text style={{ color: c.ink }}>{job.items}</Text>
            <Text style={[s.big, { color: c.ink }]}>{job.cashToCollect > 0 ? t('Collect {amount} in cash', { amount: money(job.cashToCollect, job.currency) })
              : t('{amount} paid by {method}', { amount: money(job.total, job.currency), method: t(job.paymentMethod) })}</Text>
            {job.tip > 0 && <Text style={{ color: c.ok, fontWeight: '600' }}>{t('Tip {amount} for the rider', { amount: money(job.tip, job.currency) })}</Text>}
          </View>
          <Btn label={t("Couldn't deliver")} onPress={onFailed} />
        </ScrollView>
        <View style={[s.foot, { backgroundColor: c.card, borderColor: c.line }]}>
          <View style={{ flex: 1 }}><Btn primary={!going} label={t('Start directions')} onPress={() => { setGoing(true); open(directionsUrl(job, city)); }} /></View>
          <View style={{ flex: 1 }}><Btn primary={going} label={checking ? t('Checking…') : t('Delivered')} disabled={checking} onPress={onDelivered} /></View>
        </View>
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  head: { paddingHorizontal: 16, paddingTop: 12, paddingBottom: 4 },
  body: { padding: 16, gap: 10 },
  facts: { flexDirection: 'row', gap: 10 },
  fact: { flex: 1, borderWidth: 1, borderRadius: radius.card, padding: 14 },
  card: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 4 },
  big: { fontSize: 19, fontFamily: fonts.bold },
  foot: { flexDirection: 'row', gap: 10, padding: 12, borderTopWidth: 1 },
});
