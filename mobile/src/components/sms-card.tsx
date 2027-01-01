import { useCallback, useEffect, useState } from 'react';
import { Alert, StyleSheet, View } from 'react-native';
import { Btn } from '@/components/screen';
import { Switch } from '@/components/switch';
import { Text, TextInput } from '@/components/text';
import { api, type AlertLog, type SmsGateway } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { fonts, radius, useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));

/** The Android phone that sends the outlet's text messages: order updates and booking reminders. For the manager. */
export function SmsCard() {
  const c = useColors();
  const { t } = useT();
  const { outlet } = useOutlet();
  const [sms, setSms] = useState<SmsGateway | null>(null);
  const [smsForm, setSmsForm] = useState<{ enabled: boolean; url: string; user: string; password: string } | null>(null);
  const [testPhone, setTestPhone] = useState('');
  const [alerts, setAlerts] = useState<AlertLog[]>([]);
  const id = outlet?.id;
  const load = useCallback(() => {
    if (!id) return;
    api.smsGateway(id).then(setSms).catch(() => {});
    api.alertLog(id).then(setAlerts).catch(() => {});
  }, [id]);
  useEffect(load, [load]);
  if (!outlet || !sms) return null;
  const f = smsForm ?? { enabled: sms.enabled, url: sms.url ?? '', user: sms.user ?? '', password: '' };
  const edit = (k: keyof typeof f, v: string | boolean) => setSmsForm({ ...f, [k]: v });
  return (
    <View style={{ marginTop: 16, gap: 8 }}>
      <Text style={[s.h, { color: c.ink }]}>{t('Text messages to customers')}</Text>
      <Text style={{ color: c.mute }}>{t("Customers get a text when their order is confirmed, ready to collect, and on the way. Texts go out from an Android phone at the outlet running the free SMS Gateway for Android app, on that phone's SIM plan.")}</Text>
      {outlet.countryCode === 'IN' && <Text style={{ color: c.bad }}>{t("In India, texts from a business need a sender name registered with the phone companies (DLT). An ordinary SIM may be blocked. Leave this off until that's sorted out.")}</Text>}
      <View style={s.between}>
        <Text style={{ color: c.ink, flex: 1 }}>{t('Send texts')}</Text>
        <Switch value={f.enabled} onValueChange={v => edit('enabled', v)} accessibilityLabel={t('Send texts')} />
      </View>
      <TextInput value={f.url} onChangeText={v => edit('url', v)} placeholder="http://192.168.1.20:8080" placeholderTextColor={c.mute} autoCapitalize="none"
        accessibilityLabel={t('SMS phone address')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <TextInput value={f.user} onChangeText={v => edit('user', v)} placeholder={t('Username shown in the app')} placeholderTextColor={c.mute} autoCapitalize="none"
        accessibilityLabel={t('Username shown in the app')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      <TextInput value={f.password} onChangeText={v => edit('password', v)} secureTextEntry autoCapitalize="none"
        placeholder={sms.hasPassword ? t('Password saved. Type to change it.') : t('Password shown in the app')} placeholderTextColor={c.mute}
        accessibilityLabel={t('Password shown in the app')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
      {smsForm && <Btn primary label={t('Save')} onPress={() => api.saveSmsGateway(outlet.id, f).then(x => { setSms(x); setSmsForm(null); }).catch(e => Alert.alert(t('Not saved'), err(e)))} />}
      {sms.url && (
        <View style={s.between}>
          <TextInput value={testPhone} onChangeText={setTestPhone} keyboardType="phone-pad" placeholder={t('Your mobile number')} placeholderTextColor={c.mute}
            accessibilityLabel={t('Your mobile number')} style={[s.input, { flex: 1, color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
          <Btn small label={t('Send a test')} disabled={testPhone.trim().length < 10}
            onPress={() => api.testSms(outlet.id, testPhone).then(() => Alert.alert(t('Sent'), t('Check your phone for the test message.'))).catch(e => Alert.alert(t('Not sent'), err(e))).finally(load)} />
        </View>
      )}
      {alerts.length > 0 && <Text style={[s.h, { color: c.ink, marginTop: 8 }]}>{t('Latest alerts')}</Text>}
      {alerts.slice(0, 8).map((a, i) => (
        <Text key={i} style={{ color: a.sent ? c.mute : c.bad }}>
          {a.sent ? '✓' : '✗'} {new Date(a.at).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })} · {a.channel === 'sms' ? t('Text') : a.channel === 'web' ? t('Browser') : t('Phone')} · {a.text}{a.error ? ` (${a.error})` : ''}
        </Text>
      ))}
    </View>
  );
}

const s = StyleSheet.create({
  h: { fontSize: 18, fontFamily: fonts.bold, marginBottom: 8 },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
