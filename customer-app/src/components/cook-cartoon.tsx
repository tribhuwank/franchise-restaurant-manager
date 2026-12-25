import { useEffect, useRef, useState } from 'react';
import { AccessibilityInfo, Animated, Easing, StyleSheet, View } from 'react-native';
import { SvgXml } from 'react-native-svg';
import { useIsFocused } from 'expo-router';
import { frames, paint, SCENES, scenesFor, SHEET, TURN_MS, type Layer } from '../../../web/apps/shop/src/lib/cook-scenes.ts';
import type { Track } from '@/lib/api';
import { useColors } from '@/lib/theme';

const share = (n: number, of: number) => `${(n / of) * 100}%`;

/** One piece of the drawing. The phone moves it without redrawing it, so it stays light. */
function Piece({ layer, brand, scale, moving }: { layer: Layer; brand: string; scale: number; moving: boolean }) {
  const m = layer.motion;
  const clock = useRef(new Animated.Value(0)).current;
  useEffect(() => {
    if (!m || !moving) { clock.setValue(0); return; }
    const run = Animated.loop(Animated.timing(clock, { toValue: 1, duration: m.ms, easing: Easing.linear, useNativeDriver: true }));
    run.start();
    return () => run.stop();
  }, [clock, m, moving]);
  const picture = <SvgXml xml={`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${SHEET.width} ${SHEET.height}">${paint(layer.svg, brand)}</svg>`} width="100%" height="100%" />;
  if (!m) return <View style={StyleSheet.absoluteFill}>{picture}</View>;
  const f = frames(m), inputRange = f.map(x => x.t);
  const go = (outputRange: number[]) => clock.interpolate({ inputRange, outputRange });
  return (
    <Animated.View style={[StyleSheet.absoluteFill, {
      opacity: go(f.map(x => x.fade)),
      transformOrigin: [share(m.at?.[0] ?? 0, SHEET.width), share(m.at?.[1] ?? 0, SHEET.height), 0],
      transform: [{ translateX: go(f.map(x => x.x * scale)) }, { translateY: go(f.map(x => x.y * scale)) },
        { rotate: clock.interpolate({ inputRange, outputRange: f.map(x => `${x.turn}deg`) }) }, { scale: go(f.map(x => x.size)) }],
    }]}>{picture}</Animated.View>
  );
}

/** A small cartoon of the step the order is at, the same as on the website. Only for the eye: the heading and the steps say it in words. */
export function CookCartoon({ order }: { order: Track }) {
  const c = useColors();
  const focused = useIsFocused();
  const scenes = scenesFor(order);
  const many = scenes.length > 1;
  const [width, setWidth] = useState(0);
  const [turn, setTurn] = useState(0);
  // Still until the phone says motion is fine.
  const [motion, setMotion] = useState(false);
  useEffect(() => {
    AccessibilityInfo.isReduceMotionEnabled().then(off => setMotion(!off)).catch(() => {});
    const sub = AccessibilityInfo.addEventListener('reduceMotionChanged', off => setMotion(!off));
    return () => sub.remove();
  }, []);
  const moving = motion && focused;
  useEffect(() => {
    if (!many || !moving) return;
    const id = setInterval(() => setTurn(n => n + 1), TURN_MS);
    return () => clearInterval(id);
  }, [many, moving]);
  if (scenes.length === 0) return null;
  const scene = scenes[turn % scenes.length];
  return (
    <View style={s.sheet} onLayout={e => setWidth(e.nativeEvent.layout.width)} accessible={false} accessibilityElementsHidden importantForAccessibility="no-hide-descendants" aria-hidden>
      {width > 0 && SCENES[scene].map((l, i) => <Piece key={`${scene}-${i}`} layer={l} brand={c.red} scale={width / SHEET.width} moving={moving} />)}
    </View>
  );
}

const s = StyleSheet.create({ sheet: { width: '100%', maxWidth: 420, aspectRatio: SHEET.width / SHEET.height, borderRadius: 16, overflow: 'hidden' } });
