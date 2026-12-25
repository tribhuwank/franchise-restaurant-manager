import { useState } from 'react';
import { message, shop, type CustomerSession, type SignInAnswer } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { openSite } from '@/lib/open-site';
import { useSession } from '@/lib/session';
import { useTextedCode } from '@/lib/texted-code';
import { CodeField } from './phone-code';
import { Text } from './text';
import { Btn, Card, Chips, Choice, Field, Mute, Problem } from './ui';

/**
 * number: ask for it. code: it's on its way. name: a new customer. older: an account that never proved this number, so its password is asked.
 * password: no text can be sent right now, so a password signs in or up instead.
 */
type Step = 'number' | 'code' | 'name' | 'older' | 'password';

/** Mobile number, then the code texted to it. The same for new and returning customers. */
export function SignIn() {
  const { t } = useT();
  const { start } = useSession();
  const { sent, code, setCode, ask, reset, stopListening } = useTextedCode();
  const [step, setStep] = useState<Step>('number');
  const [isNew, setIsNew] = useState(false);
  const [f, setF] = useState({ countryCode: 'NP' as 'NP' | 'IN', phone: '', name: '', password: '' });
  const [startFresh, setStartFresh] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null);
    try { await action(); } catch (e) { setError(message(e)); }
    setBusy(false);
  };
  /** Another number starts again. */
  const number = (change: { phone?: string; countryCode?: 'NP' | 'IN' }) => { setF({ ...f, ...change, password: '' }); reset(); setStartFresh(false); setStep('number'); setError(null); };
  const enter = (c: string, extra: { name?: string; password?: string; startFresh?: boolean } = {}) => run(async () => {
    stopListening();
    const { need, session } = await shop<SignInAnswer>('/account/sign-in', { countryCode: f.countryCode, phone: f.phone, code: c, ...extra });
    if (session) await start(session); else setStep(need === 'password' ? 'older' : 'name');
  });
  const textCode = () => run(async () => {
    const texted = await ask(f.countryCode, f.phone, c => enter(c));
    setStep(texted ? 'code' : 'password');
  });
  const go: Record<Step, { label: string; ready: boolean; press: () => void }> = {
    number: { label: t('Continue'), ready: f.phone.replace(/\D/g, '').length >= 10, press: textCode },
    code: { label: t('Sign in'), ready: code.length === 6, press: () => enter(code) },
    name: { label: t('Create account'), ready: f.name.trim().length >= 2, press: () => enter(code, { name: f.name, startFresh }) },
    older: { label: t('Sign in'), ready: f.password.length > 0, press: () => enter(code, { password: f.password }) },
    password: {
      label: isNew ? t('Create account') : t('Sign in'),
      ready: isNew ? f.name.trim().length >= 2 && f.password.length >= 8 : f.password.length > 0,
      press: () => run(async () => start(await shop<CustomerSession>(`/account/${isNew ? 'register' : 'login'}`, f))),
    },
  };
  const { label, ready, press } = go[step];
  const signsUp = isNew && step === 'password';
  return <>
    <Mute>{t('Keep your addresses, see past orders and order again in two taps.')}</Mute>
    <Card>
      <Chips>
        <Choice label={t('Nepal')} on={f.countryCode === 'NP'} onPress={() => number({ countryCode: 'NP' })} />
        <Choice label={t('India')} on={f.countryCode === 'IN'} onPress={() => number({ countryCode: 'IN' })} />
      </Chips>
      <Field label={t('Mobile number')} value={f.phone} onChangeText={phone => number({ phone })} keyboardType="phone-pad" autoComplete="tel" maxLength={16} />
      {step === 'number' && <Mute>{t("We text a code to this number. If we can't, you use a password instead.")}</Mute>}
      {step === 'code' && sent && <CodeField phone={f.phone} sent={sent} code={code} onCode={setCode} onResend={textCode} />}
      {step === 'name' && <Mute>{t('Your number is confirmed. What should we call you?')}</Mute>}
      {step === 'older' && <Mute>{t('This number has an older account. Enter its password once to keep its addresses and orders. After that, a code is enough.')}</Mute>}
      {step === 'password' && <>
        <Mute>{t("We can't text a code to this number right now, so please use a password.")}</Mute>
        <Chips>
          <Choice label={t('I have an account')} on={!isNew} onPress={() => setIsNew(false)} />
          <Choice label={t('New here')} on={isNew} onPress={() => setIsNew(true)} />
        </Chips>
      </>}
      {(step === 'name' || signsUp) && <Field label={t('Name')} value={f.name} onChangeText={name => setF(x => ({ ...x, name }))} autoComplete="name" maxLength={80} />}
      {(step === 'older' || step === 'password') && <Field label={t('Password')} value={f.password} onChangeText={password => setF(x => ({ ...x, password }))} secureTextEntry autoCapitalize="none"
        autoComplete={signsUp ? 'new-password' : 'current-password'} placeholder={signsUp ? t('8 or more characters') : undefined} />}
      {step === 'number' && <Mute small>{t("We use your number to sign you in and to reach you about your orders. By going on you confirm you are 18 or older, or have a parent's permission.")} <Text onPress={() => openSite('/privacy')} accessibilityRole="link" style={{ fontSize: 13, textDecorationLine: 'underline' }}>{t('Privacy')}</Text></Mute>}
      {error && <Problem>{t(error)}</Problem>}
      <Btn primary busy={busy} disabled={!ready} label={label} onPress={press} />
      {step === 'older' && <Btn small label={t("I don't know it. Start a new account")} onPress={() => { setStartFresh(true); enter(code, { startFresh: true }); }} />}
      {error && (step === 'name' || step === 'older') && <Btn small label={t('Text me a new code')} onPress={textCode} />}
    </Card>
    <Mute small>{t('Text not arriving? You can always order without an account.')}</Mute>
  </>;
}
