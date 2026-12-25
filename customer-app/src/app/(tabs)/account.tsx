import { useCallback, useEffect, useState } from 'react';
import { AppState, Linking, Platform, View } from 'react-native';
import { Text } from '@/components/text';
import { CodeField, ConfirmNumber } from '@/components/phone-code';
import { Btn, Card, Chips, Choice, Field, H2, Loading, Mute, Page, Problem, Row } from '@/components/ui';
import { alertsState, askForAlerts, type AlertsState } from '@/lib/alerts';
import { ApiError, message, shop, type Account, type PhoneCode, type Wallet } from '@/lib/api';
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
  return account ? <Mine key={account.id} account={account} /> : <SignIn />;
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

function SignIn() {
  const { t } = useT();
  const { signIn, register } = useSession();
  const [fresh, setFresh] = useState(false);
  const [f, setF] = useState({ countryCode: 'NP' as 'NP' | 'IN', phone: '', name: '', password: '' });
  // The code texted at sign-up, once it's on its way.
  const [sent, setSent] = useState<PhoneCode | null>(null);
  const [code, setCode] = useState('');
  const { busy, error, run } = useAction();
  const set = (k: 'phone' | 'name' | 'password') => (v: string) => { setF(x => ({ ...x, [k]: v })); if (k === 'phone') setSent(null); };
  const country = (countryCode: 'NP' | 'IN') => { setF({ ...f, countryCode }); setSent(null); };
  const switchTo = (isNew: boolean) => { setFresh(isNew); setSent(null); };
  const textCode = async () => {
    const c = await shop<PhoneCode>('/account/code', { countryCode: f.countryCode, phone: f.phone });
    setCode(''); setSent(c.needed ? c : null);
    return c.needed;
  };
  const create = async () => {
    if (!sent && await textCode()) return; // now the code is asked for
    await register(sent ? { ...f, code } : f);
  };
  const { name, ...login } = f;
  const ready = f.phone.replace(/\D/g, '').length >= 10 && (fresh ? name.trim().length >= 2 && f.password.length >= 8 : f.password.length > 0) && (!sent || code.length === 6);
  return (
    <Page title={fresh ? t('Create an account') : t('Sign in')}>
      <Mute>{t('Keep your addresses, see past orders and order again in two taps.')}</Mute>
      <Chips>
        <Choice label={t('Sign in')} on={!fresh} onPress={() => switchTo(false)} />
        <Choice label={t('New here')} on={fresh} onPress={() => switchTo(true)} />
      </Chips>
      <Card>
        <Chips>
          <Choice label={t('Nepal')} on={f.countryCode === 'NP'} onPress={() => country('NP')} />
          <Choice label={t('India')} on={f.countryCode === 'IN'} onPress={() => country('IN')} />
        </Chips>
        <Field label={t('Mobile number')} value={f.phone} onChangeText={set('phone')} keyboardType="phone-pad" autoComplete="tel" maxLength={16} />
        {fresh && <Field label={t('Name')} value={f.name} onChangeText={set('name')} autoComplete="name" maxLength={80} />}
        <Field label={t('Password')} value={f.password} onChangeText={set('password')} secureTextEntry autoCapitalize="none" autoComplete={fresh ? 'new-password' : 'current-password'}
          placeholder={fresh ? t('8 or more characters') : undefined} />
        {sent && <CodeField phone={f.phone} sent={sent} code={code} onCode={setCode} onResend={() => run('code', textCode)} />}
        {fresh && <Mute small>{t('We use your name and number for your orders and account. You must be 18 or older.')}</Mute>}
        {error && <Problem>{t(error)}</Problem>}
        <Btn primary busy={busy !== null} disabled={!ready} label={fresh ? t('Create account') : t('Sign in')} onPress={() => run('in', () => (fresh ? create() : signIn(login)))} />
      </Card>
      {!fresh && <Mute small>{t('Forgot your password? Call your Nepali Grains restaurant and order as a guest for now.')}</Mute>}
      <ForEveryone />
    </Page>
  );
}

const getWallet = () => shop<Wallet>('/account/wallet');
const MOVES: Record<string, string> = { TopUp: 'Top-up', Spent: 'Paid', Refund: 'Refund', Cashback: 'Cashback', Adjustment: 'Adjustment' };

function Mine({ account }: { account: Account }) {
  const c = useColors();
  const { t, lang } = useT();
  const { signOut, setAccount, deleteAccount } = useSession();
  const { data: wallet, load } = useLoad(getWallet);
  const [adding, setAdding] = useState(false);
  const [leaving, setLeaving] = useState<string | null>(null);
  const [a, setA] = useState({ label: 'Home', address: '', note: '' });
  const { busy, error, run } = useAction();
  const refresh = useCallback(() => Promise.all([load(), shop<Account>('/account').then(setAccount, () => {})]), [load, setAccount]);
  const leave = async () => {
    try { await deleteAccount(leaving!); } catch (e) {
      // An older server doesn't know this request yet.
      throw e instanceof ApiError && e.status === 404 ? new Error("This isn't switched on yet. Please ask the restaurant to delete your account.") : e;
    }
  };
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

      {leaving === null ? <Text onPress={() => setLeaving('')} accessibilityRole="button" style={{ color: c.mute, textAlign: 'center', padding: 12, textDecorationLine: 'underline' }}>{t('Delete my account')}</Text> : (
        <Card>
          <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{t('Delete my account')}</Text>
          <Mute>{t("This removes your account, saved addresses, and your name, number and address from its orders. Bills we must keep for tax stay. It can't be undone.")}</Mute>
          <Field label={t('Your password, to confirm')} value={leaving} onChangeText={setLeaving} secureTextEntry autoCapitalize="none" autoComplete="current-password" />
          {error && <Problem>{t(error)}</Problem>}
          <Btn label={t('Delete for good')} disabled={!leaving} busy={busy === 'delete'} onPress={() => run('delete', leave)} />
          <Btn primary label={t('Keep my account')} onPress={() => setLeaving(null)} />
        </Card>
      )}
    </Page>
  );
}
