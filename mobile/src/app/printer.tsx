import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { Switch } from '@/components/switch';
import { Text } from '@/components/text';
import { useRouter } from 'expo-router';
import { Btn, Choice, Screen } from '@/components/screen';
import { SmsCard } from '@/components/sms-card';
import { bluetoothAvailable, loadPrinter, printToBluetooth, savePrinter, scan, type FoundPrinter, type PrinterSettings } from '@/lib/printer';
import { useT } from '@/lib/i18n';
import { has } from '@/lib/nav';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { radius, useColors } from '@/lib/theme';

const TEST = ['Printer test', '------------------------------------------', 'If you can read this line,', 'the printer is ready.',
  '123456789012345678901234567890123456789012', 'Rs 1,234.00   ₹ 714.00'].join('\n'); // Printers only know plain Latin letters, so this stays English.

/** Pick the Bluetooth receipt printer for this phone, its paper width, and whether to print every order automatically. */
export default function PrinterScreen() {
  const c = useColors();
  const router = useRouter();
  const { t } = useT();
  const { outlet } = useOutlet();
  const { can } = useSession();
  const [saved, setSaved] = useState<PrinterSettings | null>(null);
  const [found, setFound] = useState<FoundPrinter[]>([]);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  useEffect(() => { loadPrinter().then(setSaved); }, []);
  const available = bluetoothAvailable();

  const update = async (p: PrinterSettings | null) => { setSaved(p); await savePrinter(p); };
  async function run(label: string, f: () => Promise<void>) {
    setBusy(label); setError(null); setNote(null);
    try { await f(); } catch (e) { setError(e instanceof Error ? e.message : String(e)); } finally { setBusy(null); }
  }

  return (
    <Screen title={t('Receipt printer')}>
      <View style={{ gap: 12 }}>
        {!available && (
          <Text style={{ color: c.ink }}>
            {t("Bluetooth printing works in the installed app. In Expo Go or the browser, receipts go through the phone's print service instead.")}
          </Text>
        )}
        {saved ? (
          <View style={[s.box, { borderColor: c.line }]}>
            <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700' }}>{saved.name}</Text>
            <View style={s.row}>
              <Text style={{ color: c.ink, flex: 1 }}>{t('Paper width')}</Text>
              {([58, 80] as const).map(w => <Choice key={w} on={saved.paper === w} label={`${w} mm`} onPress={() => update({ ...saved, paper: w })} />)}
            </View>
            <View style={s.row}>
              <Text style={{ color: c.ink, flex: 1 }}>{t('Print a receipt for every order')}</Text>
              <Switch value={saved.autoPrint} onValueChange={v => update({ ...saved, autoPrint: v })} accessibilityLabel={t('Print a receipt for every order')} />
            </View>
            <View style={s.row}>
              <Text style={{ color: c.ink, flex: 1 }}>{t('Open the cash drawer for cash orders')}</Text>
              <Switch value={saved.openDrawer} onValueChange={v => update({ ...saved, openDrawer: v })} accessibilityLabel={t('Open the cash drawer for cash orders')} />
            </View>
            <View style={[s.row, { flexWrap: 'wrap' }]}>
              <Btn small label={busy === 'test' ? t('Printing…') : t('Test print')} disabled={!!busy}
                onPress={() => run('test', async () => { await printToBluetooth(saved, TEST); setNote(t('Sent to the printer.')); })} />
              <Btn small label={t('Forget printer')} onPress={() => update(null)} />
            </View>
          </View>
        ) : <Text style={{ color: c.mute }}>{t("No printer set up. Receipts use the phone's print service.")}</Text>}

        {available && (
          <>
            <Btn primary label={busy === 'scan' ? t('Looking for printers…') : t('Find printers')} disabled={!!busy}
              onPress={() => run('scan', async () => { setFound([]); await scan(p => setFound(list => [...list, p])); })} />
            <Text style={{ color: c.mute }}>{t('Turn the printer on and keep it near the phone. Bluetooth LE printers show up here; most dual-mode printers do too.')}</Text>
            {found.map(p => (
              <View key={p.id} style={[s.row, s.found, { borderColor: c.line }]}>
                <Text style={{ color: c.ink, flex: 1 }}>{p.name}</Text>
                <Btn small label={t('Use this')} onPress={() => update({ id: p.id, name: p.name, paper: saved?.paper ?? 80, autoPrint: saved?.autoPrint ?? true, openDrawer: saved?.openDrawer ?? false })} />
              </View>
            ))}
          </>
        )}
        {note && <Text style={{ color: c.ok }}>{note}</Text>}
        {error && <Text style={{ color: c.bad }}>{error}</Text>}
        {/* These are on the Deliveries screen where there is one. */}
        {can('Manager') && !has(outlet, 'Online') && <SmsCard />}
        <Btn label={t('Done')} onPress={() => router.back()} />
      </View>
    </Screen>
  );
}

const s = StyleSheet.create({
  box: { borderWidth: 1, borderRadius: radius.card, padding: 16, gap: 12 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  found: { borderBottomWidth: 1, paddingVertical: 8 },
});
