import { useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Btn } from '@/components/screen';
import { PasswordForm } from '@/components/password-form';
import { api } from '@/lib/api';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

export function Login() {
  const c = useColors();
  const { signIn, adopt } = useSession();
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
  const submit = () => run(() => signIn(username.trim(), password));
  const reset = () => run(async () => {
    if (password !== again) throw new Error("The new passwords don't match.");
    await adopt(await api.resetWithCode(username.trim(), code, password));
  });
  const switchTo = (m: 'signin' | 'reset') => { setMode(m); setError(null); setPassword(''); setAgain(''); };

  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  const user = (
    <TextInput style={input} placeholder="Username" placeholderTextColor={c.mute} autoCapitalize="none" autoCorrect={false}
      value={username} onChangeText={setUsername} textContentType="username" autoComplete="username" accessibilityLabel="Username" />
  );
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.red }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={s.wrap} keyboardShouldPersistTaps="handled">
          <Text style={s.brand}>Franchise manager</Text>
          <View style={[s.card, { backgroundColor: c.bg }]}>
            {mode === 'signin' ? (
              <>
                <Text style={[s.h, { color: c.ink }]}>Sign in</Text>
                {user}
                <TextInput style={input} placeholder="Password" placeholderTextColor={c.mute} secureTextEntry value={password} onChangeText={setPassword}
                  textContentType="password" autoComplete="password" onSubmitEditing={submit} accessibilityLabel="Password" />
                {error && <Text style={{ color: c.bad }}>{error}</Text>}
                <Btn primary label={busy ? 'Signing in…' : 'Sign in'} onPress={submit} disabled={busy || !username || !password} />
                <Btn label="Forgot password?" onPress={() => switchTo('reset')} />
              </>
            ) : (
              <>
                <Text style={[s.h, { color: c.ink }]}>Reset password</Text>
                <Text style={{ color: c.mute }}>Ask your manager (or head office, if you are a manager) for a reset code. It works once, for 30 minutes.</Text>
                {user}
                <TextInput style={input} placeholder="8-digit code" placeholderTextColor={c.mute} keyboardType="number-pad" value={code} onChangeText={setCode}
                  textContentType="oneTimeCode" autoComplete="one-time-code" accessibilityLabel="Reset code" />
                <TextInput style={input} placeholder="New password (8 or more characters)" placeholderTextColor={c.mute} secureTextEntry value={password}
                  onChangeText={setPassword} textContentType="newPassword" autoComplete="new-password" accessibilityLabel="New password" />
                <TextInput style={input} placeholder="New password again" placeholderTextColor={c.mute} secureTextEntry value={again}
                  onChangeText={setAgain} textContentType="newPassword" autoComplete="new-password" onSubmitEditing={reset} accessibilityLabel="New password again" />
                {error && <Text style={{ color: c.bad }}>{error}</Text>}
                <Btn primary label={busy ? 'Saving…' : 'Set new password'} onPress={reset} disabled={busy || !username || !code || !password || !again} />
                <Btn label="Back to sign in" onPress={() => switchTo('signin')} />
              </>
            )}
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

/** Shown instead of the app when someone else set this user's password. */
export function MustChangePassword() {
  const c = useColors();
  const { user, signOut } = useSession();
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.red }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={s.wrap} keyboardShouldPersistTaps="handled">
          <View style={[s.card, { backgroundColor: c.bg }]}>
            <Text style={[s.h, { color: c.ink }]}>Choose your own password</Text>
            <PasswordForm intro={`Hi ${user?.displayName}. Your password was set by someone else, so pick a new one only you know.`} />
            <Btn label="Sign out" onPress={signOut} />
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  wrap: { flexGrow: 1, justifyContent: 'center', padding: 20, gap: 20 },
  brand: { color: '#fff', fontSize: 32, fontWeight: '800', textAlign: 'center' },
  card: { borderRadius: 18, padding: 20, gap: 12, maxWidth: 420, width: '100%', alignSelf: 'center' },
  h: { fontSize: 22, fontWeight: '800' },
  input: { minHeight: 48, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
