import { useEffect, useMemo, useRef, useState } from 'react';
import { Linking, PanResponder, Platform, Pressable, StyleSheet, View } from 'react-native';
import Svg, { Circle, Polygon } from 'react-native-svg';
import { Image } from 'expo-image';
import { Icon } from '@/components/icon';
import { Btn } from '@/components/ui';
import { Text } from '@/components/text';
import type { Outlet } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { fit, MAX_ZOOM, MIN_ZOOM, tilesFor, toPixels, toPoint, type Point, type View as MapView } from '@/lib/map';
import { radius, useColors } from '@/lib/theme';

export type Pin = Point & { icon: string; label: string };
const HEIGHT = 260;
const AREAS = ['#f2621c', '#15803d', '#2563eb', '#9333ea', '#b45309'];
// OpenStreetMap's free tiles are fine for light use and ask every app to say who it is.
const HEADERS = Platform.OS === 'web' ? undefined : { 'User-Agent': 'NepaliGrains/1.0 (com.nepaligrains.customer)' };

/**
 * A free OpenStreetMap map with emoji pins, and an outlet's delivery areas when `outlet` is given. It keeps the pins in view
 * until someone drags or zooms it. With `onPick`, a tap gives the spot.
 */
export function OrderMap({ pins, outlet, onPick }: { pins: Pin[]; outlet?: Outlet; onPick?: (p: Point) => void }) {
  const c = useColors();
  const { t } = useT();
  const [width, setWidth] = useState(0);
  const [moved, setMoved] = useState<MapView | null>(null);
  // Start wide enough to show where the outlet delivers. The server counts road distance, about 1.4 times the straight line.
  const corners = useMemo<Point[]>(() => (outlet?.zones ?? []).flatMap(z => {
    if (z.shape) return z.shape.map(([lat, lng]) => ({ lat, lng }));
    if (!z.maxKm || outlet?.latitude == null || outlet.longitude == null) return [];
    const by = z.maxKm / 1.4 / 111;
    return [{ lat: outlet.latitude + by, lng: outlet.longitude }, { lat: outlet.latitude - by, lng: outlet.longitude }];
  }), [outlet]);
  const view = moved ?? (width ? fit([...pins, ...corners], width, HEIGHT, corners.length ? 12 : 40) : null);
  const now = useRef({ view, width, onPick });
  useEffect(() => { now.current = { view, width, onPick }; });
  const start = useRef<MapView | null>(null);
  const pan = useMemo(() => PanResponder.create({
    onStartShouldSetPanResponder: () => true,
    onMoveShouldSetPanResponder: () => true,
    onPanResponderTerminationRequest: () => false,
    onPanResponderGrant: () => { start.current = now.current.view; },
    onPanResponderMove: (_, g) => {
      const from = start.current;
      if (!from || Math.abs(g.dx) + Math.abs(g.dy) < 6) return;
      const p = toPixels(from.center, from.zoom);
      setMoved({ zoom: from.zoom, center: toPoint(p.x - g.dx, p.y - g.dy, from.zoom) });
    },
    onPanResponderRelease: (e, g) => {
      const { view: v, width: w, onPick: pick } = now.current;
      if (!v || !pick || Math.abs(g.dx) + Math.abs(g.dy) >= 6) return;
      const p = toPixels(v.center, v.zoom);
      // Keep the view still, so the map doesn't jump under the finger.
      setMoved(v);
      pick(toPoint(p.x + e.nativeEvent.locationX - w / 2, p.y + e.nativeEvent.locationY - HEIGHT / 2, v.zoom));
    },
  }), []);
  const middle = view ? toPixels(view.center, view.zoom) : null;
  const place = (p: Point) => { const at = toPixels(p, view!.zoom); return { x: at.x - middle!.x + width / 2, y: at.y - middle!.y + HEIGHT / 2 }; };
  const zoom = (by: number) => view && setMoved({ ...view, zoom: Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, view.zoom + by)) });
  const home = outlet && outlet.latitude !== null && outlet.longitude !== null ? { lat: outlet.latitude, lng: outlet.longitude } : null;
  // Pixels for one kilometre here: a degree of latitude is about 111 km.
  const km = view && home ? Math.abs(toPixels({ lat: home.lat + 1 / 111, lng: home.lng }, view.zoom).y - toPixels(home, view.zoom).y) : 0;
  return (
    <View style={[s.map, { backgroundColor: c.soft }]} onLayout={e => setWidth(e.nativeEvent.layout.width)}>
      <View style={StyleSheet.absoluteFill} {...pan.panHandlers} accessible accessibilityLabel={onPick ? t('Tap where we should deliver') : t('Delivery map')}>
        {/* Nothing drawn here takes the touch, so a tap's position is always measured from the map's corner. */}
        <View style={[StyleSheet.absoluteFill, { pointerEvents: 'none' }]}>
          {view && tilesFor(view, width, HEIGHT).map(x => (
            <Image key={x.key} source={{ uri: `https://tile.openstreetmap.org/${x.z}/${x.x}/${x.y}.png`, headers: HEADERS }} cachePolicy="disk"
              style={{ position: 'absolute', left: x.left, top: x.top, width: 256, height: 256 }} />
          ))}
          {view && outlet && (
            <Svg width={width} height={HEIGHT} style={StyleSheet.absoluteFill}>
              {outlet.zones.map((z, i) => {
                const look = { fill: AREAS[i % AREAS.length], fillOpacity: 0.1, stroke: AREAS[i % AREAS.length], strokeWidth: 2 };
                if (z.shape) return <Polygon key={z.id} {...look} points={z.shape.map(([lat, lng]) => { const p = place({ lat, lng }); return `${p.x},${p.y}`; }).join(' ')} />;
                return z.maxKm && home ? <Circle key={z.id} {...look} cx={place(home).x} cy={place(home).y} r={(z.maxKm / 1.4) * km} /> : null;
              })}
            </Svg>
          )}
          {view && pins.map(p => {
            const at = place(p);
            return <View key={p.label} style={[s.pin, { left: at.x - 18, top: at.y - 18, borderColor: c.red }]}><Text style={{ fontSize: 19 }}>{p.icon}</Text></View>;
          })}
        </View>
      </View>
      <View style={s.buttons}>
        {([[1, 'Plus', t('Zoom in')], [-1, 'Minus', t('Zoom out')]] as const).map(([by, icon, label]) => (
          <Pressable key={icon} onPress={() => zoom(by)} accessibilityRole="button" accessibilityLabel={label} style={[s.zoom, { backgroundColor: c.card, borderColor: c.line }]}><Icon name={icon} color={c.ink} size={18} /></Pressable>
        ))}
      </View>
      {moved && <View style={s.reset}><Btn small label={t('Centre')} onPress={() => setMoved(null)} /></View>}
      <Text onPress={() => Linking.openURL('https://www.openstreetmap.org/copyright')} style={s.credit}>© OpenStreetMap contributors</Text>
    </View>
  );
}

const s = StyleSheet.create({
  map: { height: HEIGHT, overflow: 'hidden', borderRadius: radius.card },
  pin: { position: 'absolute', width: 36, height: 36, borderRadius: 18, borderWidth: 2, backgroundColor: '#fff', alignItems: 'center', justifyContent: 'center' },
  buttons: { position: 'absolute', right: 10, top: 10, gap: 6 },
  zoom: { width: 42, height: 42, borderRadius: 10, borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  reset: { position: 'absolute', left: 10, top: 10 },
  credit: { position: 'absolute', right: 0, bottom: 0, paddingHorizontal: 6, paddingVertical: 2, fontSize: 11, color: '#333', backgroundColor: 'rgba(255,255,255,0.8)' },
});
