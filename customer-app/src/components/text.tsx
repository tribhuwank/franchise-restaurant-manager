import { createContext, useContext } from 'react';
import { StyleSheet, Text as RNText, TextInput as RNTextInput, type TextInputProps, type TextProps, type TextStyle } from 'react-native';
import { useT } from '@/lib/i18n';
import { fonts } from '@/lib/theme';

// Use these instead of React Native's own Text and TextInput, so every word in the app has the same face and base size.
// A style's fontWeight (or one of `fonts`) picks the matching Josefin Sans file. Josefin has no Devanagari letters,
// so Nepali and Hindi use the phone's own font at the same weight.
const Nested = createContext(false);

const WEIGHTS: Record<string, TextStyle['fontWeight']> = { [fonts.regular]: '400', [fonts.medium]: '500', [fonts.semi]: '600', [fonts.bold]: '700' };
const familyFor = (w: number) => (w >= 700 ? fonts.bold : w >= 600 ? fonts.semi : w >= 500 ? fonts.medium : fonts.regular);

function face(style: TextStyle, latin: boolean, nested: boolean): TextStyle {
  // A piece of text inside another keeps its parent's face unless it asks for its own.
  if (nested && !style.fontWeight && !style.fontFamily) return {};
  if (!latin) return { fontFamily: undefined, fontWeight: style.fontWeight ?? WEIGHTS[style.fontFamily ?? ''] ?? '400' };
  const weight = style.fontWeight === 'bold' ? 700 : Number(style.fontWeight ?? WEIGHTS[style.fontFamily ?? ''] ?? 400) || 400;
  return { fontFamily: familyFor(weight), fontWeight: undefined };
}

export function Text({ style, ...props }: TextProps) {
  const nested = useContext(Nested);
  const { lang } = useT();
  const flat = StyleSheet.flatten(style) ?? {};
  return <Nested.Provider value={true}><RNText {...props} style={[!nested && s.base, !nested && !flat.lineHeight && { lineHeight: Math.round((flat.fontSize ?? 15) * 1.35) }, flat, face(flat, lang === 'en', nested)]} /></Nested.Provider>;
}

export function TextInput({ style, ...props }: TextInputProps) {
  const { lang } = useT();
  const flat = StyleSheet.flatten(style) ?? {};
  return <RNTextInput {...props} style={[flat, face(flat, lang === 'en', false)]} />;
}

const s = StyleSheet.create({ base: { fontSize: 15 } });
