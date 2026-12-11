import { useColorScheme } from 'react-native';

const palette = {
  light: { bg: '#ffffff', ink: '#1d1410', mute: '#6d5d57', soft: '#fbeee9', line: '#ecdcd6', red: '#d63a1f', ok: '#137a4b', bad: '#c0261a', card: '#ffffff' },
  dark: { bg: '#140c0a', ink: '#f5ece8', mute: '#b9a8a1', soft: '#241512', line: '#3a2420', red: '#e2553a', ok: '#5fd39b', bad: '#ff7a6b', card: '#1c110e' },
};
export type Palette = typeof palette.light;
export const useColors = (): Palette => palette[useColorScheme() === 'dark' ? 'dark' : 'light'];
