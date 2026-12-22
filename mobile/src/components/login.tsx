import { useState } from 'react';
import { Image, KeyboardAvoidingView, Platform, ScrollView, StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Btn } from '@/components/screen';
import { PasswordForm } from '@/components/password-form';
import { api, ApiError } from '@/lib/api';
import { LangSwitch, useT } from '@/lib/i18n';
import { useSession } from '@/lib/session';
import { useOutbox } from '@/lib/outbox';
import { cleanCode, setRestaurant, useRestaurant } from '@/lib/restaurant';
import { fonts, MAIN_NAME, radius, useBrand, useBrandName, useColors } from '@/lib/theme';

export function Login() {
  const c = useColors();
  const { signIn, adopt } = useSession();
  const { t } = useT();
  const [mode, setMode] = useState<'signin' | 'reset'>('signin');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [again, setAgain] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError(null);
    try { await action(); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); }
  }
  // Set once the password is right and the server wants the code from their authenticator app.
  const [asked, setAsked] = useState(false);
  const [second, setSecond] = useState('');
  const needsCode = (e: unknown) => e instanceof ApiError && e.need === 'two-step-code';
  const submit = () => run(() => signIn(username.trim(), password, asked ? second.trim() : undefined).catch(e => {
    if (!needsCode(e)) throw e;
    setSecond('');
    if (asked) throw e;
    setAsked(true);
  }));
  const reset = () => run(async () => {
    if (password !== again) throw new Error(t("The new passwords don't match."));
    try { await adopt(await api.resetWithCode(username.trim(), code, password)); }
    catch (e) {
      if (!needsCode(e)) throw e;
      // The new password is saved; what's left is signing in with it and their code.
      setMode('signin'); setAsked(true); setCode(''); setAgain('');
    }
  });
  const switchTo = (m: 'signin' | 'reset') => { setMode(m); setError(null); setPassword(''); setAgain(''); };

  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const user = (
    <TextInput style={input} placeholder={t('Username')} placeholderTextColor={c.mute} autoCapitalize="none" autoCorrect={false}
      value={username} onChangeText={setUsername} textContentType="username" autoComplete="username" accessibilityLabel={t('Username')} />
  );
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.bg }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={s.wrap} keyboardShouldPersistTaps="handled">
          <Mark />
          <View style={{ alignSelf: 'center' }}><LangSwitch /></View>
          <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
            {mode === 'signin' && asked ? (
              <>
                <Text style={[s.h, { color: c.ink }]}>{t('One more step')}</Text>
                <Text style={{ color: c.mute }}>{t('Type the 6 digits from your authenticator app, or one of your recovery codes.')}</Text>
                <TextInput style={input} placeholder={t('Code')} placeholderTextColor={c.mute} value={second} onChangeText={setSecond} autoFocus autoCapitalize="characters" autoCorrect={false}
                  textContentType="oneTimeCode" autoComplete="one-time-code" maxLength={20} onSubmitEditing={submit} accessibilityLabel={t('Code')} />
                {error && <Text style={{ color: c.bad }}>{error}</Text>}
                <Btn primary label={busy ? t('Signing in…') : t('Sign in')} onPress={submit} disabled={busy || !second.trim()} />
                <Btn label={t('Back to sign in')} onPress={() => { setAsked(false); setSecond(''); switchTo('signin'); }} />
              </>
            ) : mode === 'signin' ? (
              <>
                <Text style={[s.h, { color: c.ink }]}>{t('Sign in')}</Text>
                {user}
                <TextInput style={input} placeholder={t('Password')} placeholderTextColor={c.mute} secureTextEntry value={password} onChangeText={setPassword}
                  textContentType="password" autoComplete="password" onSubmitEditing={submit} accessibilityLabel={t('Password')} />
                {error && <Text style={{ color: c.bad }}>{error}</Text>}
                <Btn primary label={busy ? t('Signing in…') : t('Sign in')} onPress={submit} disabled={busy || !username || !password} />
                <Btn label={t('Forgot password?')} onPress={() => switchTo('reset')} />
                <RestaurantPicker />
              </>
            ) : (
              <>
                <Text style={[s.h, { color: c.ink }]}>{t('Reset password')}</Text>
                <Text style={{ color: c.mute }}>{t('Ask your manager (or head office, if you are a manager) for a reset code. It works once, for 30 minutes.')}</Text>
                {user}
                <TextInput style={input} placeholder={t('8-digit code')} placeholderTextColor={c.mute} keyboardType="number-pad" value={code} onChangeText={setCode}
                  textContentType="oneTimeCode" autoComplete="one-time-code" accessibilityLabel={t('Reset code')} />
                <TextInput style={input} placeholder={t('New password (8 or more characters)')} placeholderTextColor={c.mute} secureTextEntry value={password}
                  onChangeText={setPassword} textContentType="newPassword" autoComplete="new-password" accessibilityLabel={t('New password')} />
                <TextInput style={input} placeholder={t('New password again')} placeholderTextColor={c.mute} secureTextEntry value={again}
                  onChangeText={setAgain} textContentType="newPassword" autoComplete="new-password" onSubmitEditing={reset} accessibilityLabel={t('New password again')} />
                {error && <Text style={{ color: c.bad }}>{error}</Text>}
                <Btn primary label={busy ? t('Saving…') : t('Set new password')} onPress={reset} disabled={busy || !username || !code || !password || !again} />
                <Btn label={t('Back to sign in')} onPress={() => switchTo('signin')} />
              </>
            )}
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

/** The restaurant's logo or name, so staff see where they are signing in. */
function Mark() {
  const c = useColors();
  const logo = useBrand()?.logoUrl;
  const name = useBrandName();
  if (name === MAIN_NAME) return <Image source={require('../../assets/images/logo.png')} style={s.logo} resizeMode="contain" accessibilityLabel={name} />;
  return (
    <View style={{ alignItems: 'center', gap: 12 }}>
      {logo && <Image source={{ uri: logo }} style={{ width: 120, height: 120 }} resizeMode="contain" accessibilityLabel={name} />}
      <Text style={[s.h, { color: c.ink, textAlign: 'center' }]}>{name}</Text>
    </View>
  );
}

/** For staff of another restaurant on the same server: type its code once. */
function RestaurantPicker() {
  const c = useColors();
  const { t } = useT();
  const { pending } = useOutbox();
  const now = useRestaurant() ?? '';
  const [open, setOpen] = useState(false);
  const [code, setCode] = useState(now);
  // Orders waiting to be sent belong to the restaurant this phone is on now, so they go out first.
  if (pending.length > 0) return null;
  if (!open) return <Btn small label={now ? t('Restaurant code: {code}', { code: now }) : t('Working at another restaurant?')} onPress={() => setOpen(true)} />;
  return (
    <View style={{ gap: 8 }}>
      <Text style={{ color: c.mute }}>{t('Type the restaurant code your manager gave you. Leave it empty for {main}.', { main: '…' }).replace('…', MAIN_NAME)}</Text>
      <TextInput style={[s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }]} placeholder={t('Restaurant code')} placeholderTextColor={c.mute}
        autoCapitalize="none" autoCorrect={false} value={code} onChangeText={setCode} accessibilityLabel={t('Restaurant code')} />
      <Btn small label={t('Use this restaurant')} onPress={() => { setOpen(false); setRestaurant(cleanCode(code)); }} />
    </View>
  );
}

/** Shown instead of the app when someone else set this user's password. */
export function MustChangePassword() {
  const c = useColors();
  const { user, signOut } = useSession();
  const { t } = useT();
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.bg }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={s.wrap} keyboardShouldPersistTaps="handled">
          <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
            <Text style={[s.h, { color: c.ink }]}>{t('Choose your own password')}</Text>
            <PasswordForm intro={t('Hi {name}. Your password was set by someone else, so pick a new one only you know.', { name: user?.displayName ?? '' })} />
            <Btn label={t('Sign out')} onPress={signOut} />
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  wrap: { flexGrow: 1, justifyContent: 'center', padding: 20, gap: 20 },
  logo: { width: 150, height: 166, borderRadius: radius.card, alignSelf: 'center' },
  card: { borderRadius: radius.card, borderWidth: 1, padding: 20, gap: 12, maxWidth: 420, width: '100%', alignSelf: 'center' },
  h: { fontSize: 22, fontFamily: fonts.bold },
  input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, fontFamily: fonts.regular, paddingHorizontal: 12, fontSize: 16 },
});
