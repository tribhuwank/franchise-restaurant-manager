import { useState } from 'react';
import { KeyboardAvoidingView, Platform, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Btn } from '@/components/screen';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

export function Login() {
  const c = useColors();
  const { signIn } = useSession();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try { await signIn(username.trim(), password); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); }
  }

  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.red }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={s.wrap}>
        <Text style={s.brand}>Franchise manager</Text>
        <View style={[s.card, { backgroundColor: c.bg }]}>
          <Text style={[s.h, { color: c.ink }]}>Sign in</Text>
          <TextInput style={input} placeholder="Username" placeholderTextColor={c.mute} autoCapitalize="none" autoCorrect={false}
            value={username} onChangeText={setUsername} textContentType="username" autoComplete="username" accessibilityLabel="Username" />
          <TextInput style={input} placeholder="Password" placeholderTextColor={c.mute} secureTextEntry value={password} onChangeText={setPassword}
            textContentType="password" autoComplete="password" onSubmitEditing={submit} accessibilityLabel="Password" />
          {error && <Text style={{ color: c.bad }}>{error}</Text>}
          <Btn primary label={busy ? 'Signing in…' : 'Sign in'} onPress={submit} disabled={busy || !username || !password} />
        </View>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  wrap: { flex: 1, justifyContent: 'center', padding: 20, gap: 20 },
  brand: { color: '#fff', fontSize: 32, fontWeight: '800', textAlign: 'center' },
  card: { borderRadius: 18, padding: 20, gap: 12, maxWidth: 420, width: '100%', alignSelf: 'center' },
  h: { fontSize: 22, fontWeight: '800' },
  input: { minHeight: 48, borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, fontSize: 16 },
});
