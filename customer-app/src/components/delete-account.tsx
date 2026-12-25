import { useState } from 'react';
import { message, type Account } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useSession } from '@/lib/session';
import { useTextedCode } from '@/lib/texted-code';
import { fonts, useColors } from '@/lib/theme';
import { CodeField } from './phone-code';
import { Text } from './text';
import { Btn, Card, Field, Mute, Problem } from './ui';

/** Confirmed with a new code, or with the password on an account that has one. */
export function DeleteAccount({ account }: { account: Account }) {
  const c = useColors();
  const { t } = useT();
  const { deleteAccount } = useSession();
  const { sent, code, setCode, ask: text, reset, stopListening } = useTextedCode();
  const [open, setOpen] = useState(false);
  const [password, setPassword] = useState('');
  const [off, setOff] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null);
    try { await action(); } catch (e) { setError(message(e)); }
    setBusy(false);
  };
  // An arriving code is only filled in: deleting always takes a tap.
  const ask = () => run(async () => setOff(!await text(account.countryCode, account.phone, () => {})));
  const remove = () => run(async () => { stopListening(); await deleteAccount(sent ? { code } : { password }); });
  const keep = () => { setOpen(false); setPassword(''); setOff(false); setError(null); reset(); };
  if (!open) return <Text onPress={() => setOpen(true)} accessibilityRole="button" style={{ color: c.mute, textAlign: 'center', padding: 12, textDecorationLine: 'underline' }}>{t('Delete my account')}</Text>;
  return (
    <Card>
      <Text style={{ color: c.ink, fontFamily: fonts.bold, fontSize: 17 }}>{t('Delete my account')}</Text>
      <Mute>{t("This removes your account, saved addresses, and your name, number and address from its orders. Bills we must keep for tax stay. It can't be undone.")}</Mute>
      {sent ? <CodeField phone={account.phone} sent={sent} code={code} onCode={setCode} onResend={ask} />
        : account.hasPassword ? <Field label={t('Your password, to confirm')} value={password} onChangeText={setPassword} secureTextEntry autoCapitalize="none" autoComplete="current-password" />
        : <Mute>{t("We text you a code to make sure it's you.")}</Mute>}
      {off && <Mute>{t("We can't send texts right now. Please try again later.")}</Mute>}
      {error && <Problem>{t(error)}</Problem>}
      {(sent || account.hasPassword) && <Btn label={t('Delete for good')} disabled={sent ? code.length !== 6 : !password} busy={busy} onPress={remove} />}
      {!sent && <Btn label={t('Text me a code')} busy={busy} onPress={ask} />}
      <Btn primary label={t('Keep my account')} onPress={keep} />
    </Card>
  );
}
