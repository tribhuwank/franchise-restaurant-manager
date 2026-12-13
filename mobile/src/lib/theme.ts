import { useColorScheme } from 'react-native';

// Light, airy surfaces with an indigo accent and warm beige lines, in the style the owner picked (4rth.ai).
const palette = {
  light: { bg: '#ffffff', page: '#fbfbf9', ink: '#1c1917', mute: '#6b7280', soft: '#f4f3ee', line: '#e5e3d5', red: '#4f46e5', teal: '#0d9488', tint: '#eef0ff',
    ok: '#0f7a55', bad: '#dc2626', card: '#ffffff' },
  dark: { bg: '#070b19', page: '#070b19', ink: '#f1f5f9', mute: '#94a3b8', soft: '#141c2f', line: '#1e293b', red: '#6d66ef', teal: '#2dd4bf', tint: '#1b2150',
    ok: '#34d399', bad: '#f87171', card: '#0f1629' },
};
export type Palette = typeof palette.light;
export const useColors = (): Palette => palette[useColorScheme() === 'dark' ? 'dark' : 'light'];

/** Josefin Sans, loaded in the root layout. Falls back to the system font until it's ready. */
export const fonts = { regular: 'JosefinSans_400Regular', medium: 'JosefinSans_500Medium', semi: 'JosefinSans_600SemiBold', bold: 'JosefinSans_700Bold' };
export const shadow = { shadowColor: '#000', shadowOpacity: 0.06, shadowRadius: 24, shadowOffset: { width: 0, height: 4 }, elevation: 2 };
