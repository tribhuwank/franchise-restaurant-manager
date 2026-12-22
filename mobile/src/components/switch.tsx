import { Switch as RNSwitch, type SwitchProps } from 'react-native';
import { useColors } from '@/lib/theme';

/** The on/off switch in the app's colours: green when on. */
export function Switch(props: SwitchProps) {
  const c = useColors();
  return <RNSwitch trackColor={{ true: c.ok, false: c.line }} thumbColor="#ffffff" ios_backgroundColor={c.line} {...props}
    {...{ activeThumbColor: '#ffffff' } /* the browser build's name for the "on" thumb */} />;
}
