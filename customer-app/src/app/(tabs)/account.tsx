import { useCallback, useEffect, useState } from 'react';
import { AppState, Linking, Platform, View } from 'react-native';
import { Text } from '@/components/text';
import { DeleteAccount } from '@/components/delete-account';
import { ConfirmNumber } from '@/components/phone-code';
import { SignIn } from '@/components/sign-in';
import { Btn, Card, Chips, Choice, Field, H2, Loading, Mute, Page, Problem, Row } from '@/components/ui';
import { alertsState, askForAlerts, type AlertsState } from '@/lib/alerts';
import { message, shop, type Account, type Wallet } from '@/lib/api';
import { rupees } from '@/lib/checkout';
import { dateLocale, useT } from '@/lib/i18n';
import { openSite } from '@/lib/open-site';
import { useSession } from '@/lib/session';
import { LANGS } from '@/lib/strings';
import { fonts, useColors } from '@/lib/theme';
import { useLoad } from '@/lib/use-load';

export default function AccountScreen() {
  const { t } = useT();
  const { account } = useSession();
  if (account === undefined) return <Page title={t('Account')}><Loading /></Page>;
  return account ? <Mine key={account.id} account={account} /> : <Page title={t('Sign in')}><SignIn /><ForEveryone /></Page>;
}

function useAction() {
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const run = async (name: string, action: () => Promise<unknown>) => {
    setBusy(name); setError(null);
    try { await action(); } catch (e) { setError(message(e)); }
    setBusy(null);
  };
  return { busy, error, run };
}

/** Whether order alerts are on, and the way to turn them on after saying no. */
function OrderAlerts() {
  const { t } = useT();
  const [state, setState] = useState<AlertsState | null>(null);
  useEffect(() => {
    const look = () => { alertsState().then(setState, () => {}); };
    look();
    // They may come back from the phone's settings.
    const sub = AppState.addEventListener('change', s => { if (s === 'active') look(); });
    return () => sub.remove();
  }, []);
  if (state === null) return null;
  return <>
    <H2>{t('Order alerts')}</H2>
    <Mute>{t(state === 'on' ? 'On. We tell you when your order moves on.' : 'Off. Turn them on to hear when your order moves on.')}</Mute>
    {state !== 'on' && <Btn small icon="Bell" label={t('Turn on order alerts')} onPress={() => (state === 'blocked' ? Linking.openSettings() : askForAlerts().then(setState)).catch(() => {})} />}
  </>;
}

/** Language, order alerts and the privacy notice, signed in or not. */
function ForEveryone() {
  const { t, lang, setLang } = useT();
  return <>
    <H2>{t('Language')}</H2>
    <Chips>{LANGS.map(l => <Choice key={l.code} label={l.label} on={l.code === lang} onPress={() => setLang(l.code)} />)}</Chips>
    {Platform.OS !== 'web' && <OrderAlerts />}
    <Btn small icon="ShieldCheck" label={t('Privacy')} onPress={() => openSite('/privacy')} />
    <Btn small label={t('Terms')} onPress={() => openSite('/terms')} />
    <Btn small label={t('Who we are')} onPress={() => openSite('/about')} />
  </>;
}

const getWallet = () => shop<Wallet>('/account/wallet');
const MOVES: Record<string, string> = { TopUp: 'Top-up', Spent: 'Paid', Refund: 'Refund', Cashback: 'Cashback', Adjustment: 'Adjustment' };

function Mine({ account }: { account: Account }) {
  const c = useColors();
  const { t, lang } = useT();
  const { signOut, setAccount } = useSession();
  const { data: wallet, load } = useLoad(getWallet);
  const [adding, setAdding] = useState(false);
  const [a, setA] = useState({ label: 'Home', address: '', note: '' });
  const { busy, error, run } = useAction();
  const refresh = useCallback(() => Promise.all([load(), shop<Account>('/account').then(setAccount, () => {})]), [load, setAccount]);
  return (
    <Page title={account.name} sub={account.phone} onRefresh={refresh}>
      {error && <Problem>{t(error)}</Problem>}
      {account.phoneVerified === false && <ConfirmNumber account={account} onDone={a => { setAccount(a); load(); }} />}
      {wallet && (
        <View style={{ borderRadius: 16, padding: 18, gap: 4, backgroundColor: c.red }}>
          <Text style={{ color: c.on, fontFamily: fonts.semi }}>{t('Nepali Grains wallet')}</Text>
          <Text style={{ color: c.on, fontFamily: fonts.bold, fontSize: 30 }}>{rupees(wallet.balance, wallet.currency)}</Text>
          <Text style={{ color: c.on, fontSize: 13 }}>{t('Top up at any of our restaurants. Pay with it when you order.')}</Text>
        </View>
      )}
      {!!wallet?.entries.length && <Card>
        {wallet.entries.slice(0, 5).map((e, i) => (
          <Row key={i} value={`${e.amount > 0 ? '+' : '−'}${rupees(Math.abs(e.amount), wallet.currency)}`}
            label={`${t(MOVES[e.kind] ?? e.kind)}${e.outlet ? ` · ${e.outlet}` : ''} · ${new Date(e.at).toLocaleDateString(dateLocale(lang), { day: 'numeric', month: 'short' })}`} />
        ))}
      </Card>}

      <H2>{t('Saved addresses')}</H2>
      {account.addresses.map(x => (
        <Card key={x.id}>
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
            <View style={{ flex: 1 }}>
              <Text style={{ color: c.ink, fontFamily: fonts.semi }}>{t(x.label)}</Text>
              <Mute small>{x.address}{x.note ? ` · ${x.note}` : ''}</Mute>
            </View>
            <Btn small icon="Trash2" label={t('Remove')} busy={busy === `rm${x.id}`} onPress={() => run(`rm${x.id}`, async () => setAccount(await shop<Account>(`/account/addresses/${x.id}`, undefined, 'DELETE')))} />
          </View>
        </Card>
      ))}
      {adding ? (
        <Card>
          <Chips>{['Home', 'Work', 'Other'].map(l => <Choice key={l} label={t(l)} on={a.label === l} onPress={() => setA({ ...a, label: l })} />)}</Chips>
          <Field label={t('Address')} value={a.address} onChangeText={address => setA(x => ({ ...x, address }))} multiline maxLength={200} autoComplete="street-address" />
          <Field label={t('Directions for the rider')} optional value={a.note} onChangeText={note => setA(x => ({ ...x, note }))} maxLength={200} />
          <Btn primary label={t('Save address')} disabled={a.address.trim().length < 5} busy={busy === 'add'} onPress={() => run('add', async () => {
            setAccount(await shop<Account>('/account/addresses', a));
            setAdding(false); setA({ label: 'Home', address: '', note: '' });
          })} />
        </Card>
      ) : <Btn icon="Plus" label={t('Add an address')} onPress={() => setAdding(true)} />}

      <ForEveryone />
      <Btn label={t('Sign out')} busy={busy === 'out'} onPress={() => run('out', signOut)} />

      <DeleteAccount account={account} />
    </Page>
  );
}
