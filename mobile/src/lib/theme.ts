import { useColorScheme } from 'react-native';

// Warm orange on light grey with white cards, matching the owner's reference designs (2026-12-13).
const palette = {
  light: { bg: '#ffffff', page: '#f4f4f2', ink: '#1c1917', mute: '#78716c', soft: '#f5f4f1', line: '#ebe9e4', red: '#f2621c', teal: '#15803d', tint: '#fff1e8',
    ok: '#15803d', bad: '#dc2626', card: '#ffffff' },
  dark: { bg: '#1c1917', page: '#0f0d0c', ink: '#f5f5f4', mute: '#a8a29e', soft: '#292524', line: '#3a3532', red: '#ff8a4c', teal: '#4ade80', tint: '#3a2214',
    ok: '#4ade80', bad: '#f87171', card: '#1c1917' },
};
export type Palette = typeof palette.light;
export const useColors = (): Palette => palette[useColorScheme() === 'dark' ? 'dark' : 'light'];

/** Josefin Sans, loaded in the root layout. Falls back to the system font until it's ready. */
export const fonts = { regular: 'JosefinSans_400Regular', medium: 'JosefinSans_500Medium', semi: 'JosefinSans_600SemiBold', bold: 'JosefinSans_700Bold' };
export const shadow = { shadowColor: '#000', shadowOpacity: 0.06, shadowRadius: 24, shadowOffset: { width: 0, height: 4 }, elevation: 2 };
