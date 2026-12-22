import { useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn } from '@/components/screen';
import { api } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useSession } from '@/lib/session';
import { radius, useColors } from '@/lib/theme';

/** Change your own password. Other phones signed in as you are signed out; this one gets a fresh session. */
export function PasswordForm({ intro, onDone }: { intro?: string; onDone?: () => void }) {
  const c = useColors();
  const { adopt } = useSession();
  const { t } = useT();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [again, setAgain] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (next !== again) { setError(t("The new passwords don't match.")); return; }
    setBusy(true);
    setError(null);
    try { await adopt(await api.changePassword(current, next)); onDone?.(); }
    catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); }
  }

  const input = [s.input, { borderColor: c.line, color: c.ink, backgroundColor: c.card }];
  return (
    <View style={{ gap: 12 }}>
      {intro && <Text style={{ color: c.ink }}>{intro}</Text>}
      <TextInput style={input} placeholder={t('Current password')} placeholderTextColor={c.mute} secureTextEntry value={current} onChangeText={setCurrent}
        textContentType="password" autoComplete="current-password" accessibilityLabel={t('Current password')} />
      <TextInput style={input} placeholder={t('New password (8 or more characters)')} placeholderTextColor={c.mute} secureTextEntry value={next} onChangeText={setNext}
        textContentType="newPassword" autoComplete="new-password" accessibilityLabel={t('New password')} />
      <TextInput style={input} placeholder={t('New password again')} placeholderTextColor={c.mute} secureTextEntry value={again} onChangeText={setAgain}
        textContentType="newPassword" autoComplete="new-password" onSubmitEditing={submit} accessibilityLabel={t('New password again')} />
      {error && <Text style={{ color: c.bad }}>{error}</Text>}
      <Btn primary label={busy ? t('Saving…') : t('Save new password')} onPress={submit} disabled={busy || !current || !next || !again} />
    </View>
  );
}

const s = StyleSheet.create({ input: { minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 } });
