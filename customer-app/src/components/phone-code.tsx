import { useEffect, useState } from 'react';
import { View } from 'react-native';
import { message, shop, type Account, type PhoneCode } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { Btn, Card, Field, H2, Mute, Problem } from './ui';

/** Where the texted code goes, and a button for a new one after the wait the server asks for. */
export function CodeField({ phone, sent, code, onCode, onResend }: { phone: string; sent: PhoneCode; code: string; onCode: (c: string) => void; onResend: () => void }) {
  const { t } = useT();
  const [ready, setReady] = useState(false);
  useEffect(() => {
    const wait = setTimeout(() => setReady(true), sent.resendSeconds * 1000);
    return () => clearTimeout(wait);
  }, [sent]);
  return (
    <View style={{ gap: 10 }}>
      <Mute>{t('We texted a code to {phone}. It works for {n} minutes.', { phone, n: sent.validMinutes })}</Mute>
      <Field label={t('Code from the text')} value={code} onChangeText={v => onCode(v.replace(/\D/g, '').slice(0, 6))} keyboardType="number-pad" autoComplete="sms-otp" textContentType="oneTimeCode" autoFocus />
      {ready ? <Btn small label={t('Text me a new code')} onPress={() => { setReady(false); onResend(); }} /> : <Mute small>{t('No text yet? You can ask again in a minute.')}</Mute>}
    </View>
  );
}

/** For an account whose number was never checked: until it is, the wallet on that number stays closed. */
export function ConfirmNumber({ account, onDone }: { account: Account; onDone: (a: Account) => void }) {
  const { t } = useT();
  const [sent, setSent] = useState<PhoneCode | null>(null);
  const [code, setCode] = useState('');
  const [off, setOff] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null);
    try { await action(); } catch (e) { setError(message(e)); }
    setBusy(false);
  };
  const ask = () => run(async () => {
    const c = await shop<PhoneCode>('/account/code', { countryCode: account.countryCode, phone: account.phone });
    setCode(''); setSent(c.needed ? c : null); setOff(!c.needed);
  });
  const confirm = () => run(async () => onDone(await shop<Account>('/account/verify', { code })));
  return (
    <Card>
      <H2>{t('Confirm your mobile number')}</H2>
      <Mute>{t('We text you a code, so nobody else can use your wallet. Everything else already works.')}</Mute>
      {sent && <CodeField phone={account.phone} sent={sent} code={code} onCode={setCode} onResend={ask} />}
      {off && <Mute>{t("We can't send texts right now. Please try again later.")}</Mute>}
      {error && <Problem>{t(error)}</Problem>}
      {sent ? <Btn primary label={t('Confirm')} disabled={code.length !== 6} busy={busy} onPress={confirm} /> : <Btn label={t('Text me a code')} busy={busy} onPress={ask} />}
    </Card>
  );
}
