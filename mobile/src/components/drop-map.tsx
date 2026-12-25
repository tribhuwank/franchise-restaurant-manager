import { useEffect, useMemo, useRef, useState } from 'react';
import { Linking, PanResponder, Platform, StyleSheet, View } from 'react-native';
import { Image } from 'expo-image';
import { Btn } from '@/components/screen';
import { Text } from '@/components/text';
import { useT } from '@/lib/i18n';
import { fit, MAX_ZOOM, MIN_ZOOM, tilesFor, toPixels, toPoint, type Point, type View as MapView } from '@/lib/map';
import { useColors } from '@/lib/theme';

export type Pin = Point & { icon: string; label: string };
const HEIGHT = 260;
// OpenStreetMap's free tiles are fine for light use and ask every app to say who it is.
const HEADERS = Platform.OS === 'web' ? undefined : { 'User-Agent': 'NepaliGrainsStaff/1.1 (com.nepaligrains.staff)' };

/** A free OpenStreetMap map with emoji pins. It keeps every pin in view until someone drags or zooms it. */
export function DropMap({ pins }: { pins: Pin[] }) {
  const c = useColors();
  const { t } = useT();
  const [width, setWidth] = useState(0);
  const [moved, setMoved] = useState<MapView | null>(null);
  const view = moved ?? (width ? fit(pins, width, HEIGHT) : null);
  const latest = useRef(view);
  useEffect(() => { latest.current = view; });
  const start = useRef<MapView | null>(null);
  const pan = useMemo(() => PanResponder.create({
    onMoveShouldSetPanResponder: (_, g) => Math.abs(g.dx) + Math.abs(g.dy) > 4,
    onPanResponderGrant: () => { start.current = latest.current; },
    onPanResponderMove: (_, g) => {
      const from = start.current;
      if (!from) return;
      const p = toPixels(from.center, from.zoom);
      setMoved({ zoom: from.zoom, center: toPoint(p.x - g.dx, p.y - g.dy, from.zoom) });
    },
  }), []);
  const middle = view ? toPixels(view.center, view.zoom) : null;
  const zoom = (by: number) => view && setMoved({ ...view, zoom: Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, view.zoom + by)) });
  return (
    <View style={[s.map, { backgroundColor: c.soft }]} onLayout={e => setWidth(e.nativeEvent.layout.width)} accessibilityLabel={t('Delivery map')}>
      <View style={StyleSheet.absoluteFill} {...pan.panHandlers}>
        {view && tilesFor(view, width, HEIGHT).map(x => (
          <Image key={x.key} source={{ uri: `https://tile.openstreetmap.org/${x.z}/${x.x}/${x.y}.png`, headers: HEADERS }} cachePolicy="disk"
            style={{ position: 'absolute', left: x.left, top: x.top, width: 256, height: 256 }} accessible={false} />
        ))}
        {view && middle && pins.map(p => {
          const at = toPixels(p, view.zoom);
          return (
            <View key={p.label} accessible accessibilityLabel={p.label}
              style={[s.pin, { left: at.x - middle.x + width / 2 - 18, top: at.y - middle.y + HEIGHT / 2 - 18, borderColor: c.red }]}>
              <Text style={{ fontSize: 19 }}>{p.icon}</Text>
            </View>
          );
        })}
      </View>
      <View style={s.buttons}>
        <Btn small label="+" onPress={() => zoom(1)} />
        <Btn small label="−" onPress={() => zoom(-1)} />
      </View>
      {moved && <View style={s.reset}><Btn small label={t('Centre')} onPress={() => setMoved(null)} /></View>}
      <Text onPress={() => Linking.openURL('https://www.openstreetmap.org/copyright')} style={s.credit}>© OpenStreetMap contributors</Text>
    </View>
  );
}

const s = StyleSheet.create({
  map: { height: HEIGHT, overflow: 'hidden' },
  pin: { position: 'absolute', width: 36, height: 36, borderRadius: 18, borderWidth: 2, backgroundColor: '#fff', alignItems: 'center', justifyContent: 'center' },
  buttons: { position: 'absolute', right: 10, top: 10, gap: 6 },
  reset: { position: 'absolute', left: 10, top: 10 },
  credit: { position: 'absolute', right: 0, bottom: 0, paddingHorizontal: 6, paddingVertical: 2, fontSize: 11, color: '#333', backgroundColor: 'rgba(255,255,255,0.8)' },
});
