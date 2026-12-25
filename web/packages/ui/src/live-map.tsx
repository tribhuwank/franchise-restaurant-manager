"use client";
import { useEffect, useRef } from "react";
import type { Map as LeafletMap, LayerGroup } from "leaflet";
import "leaflet/dist/leaflet.css";

export type MapPin = { lat: number; lng: number; kind: "outlet" | "rider" | "drop"; label: string };
/** A delivery area: a drawn shape and/or a circle (radius in straight-line km). */
export type MapArea = { label: string; color: string; points?: [number, number][] | null; center?: [number, number]; radiusKm?: number | null; dashed?: boolean };
/** Colors for areas, in order; the same area keeps its color everywhere. */
export const AREA_COLORS = ["#2f7d4f", "#b8860b", "#8a3d14", "#3b6ea8", "#7a4fa0", "#b03a48"];

const ICON: Record<MapPin["kind"], string> = { outlet: "🍲", rider: "🛵", drop: "🏠" };

/**
 * OpenStreetMap with emoji pins. Tiles come from tile.openstreetmap.org, which is fine for light use;
 * set NEXT_PUBLIC_MAP_TILES to a paid tile service's URL template for heavy traffic.
 */
export function LiveMap({ pins, height = 260, areas = [], onPick, label = "Delivery map" }:
  { pins: MapPin[]; height?: number; areas?: MapArea[]; onPick?: (lat: number, lng: number) => void; label?: string }) {
  const pick = useRef(onPick);
  useEffect(() => { pick.current = onPick; }, [onPick]);
  const box = useRef<HTMLDivElement>(null);
  const map = useRef<LeafletMap | null>(null);
  const layer = useRef<LayerGroup | null>(null);
  const fitted = useRef(0);

  useEffect(() => {
    let gone = false;
    import("leaflet").then(L => {
      if (gone || !box.current || map.current) return;
      map.current = L.map(box.current, { zoomControl: true, attributionControl: true });
      L.tileLayer(process.env.NEXT_PUBLIC_MAP_TILES ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19, attribution: "© OpenStreetMap contributors",
      }).addTo(map.current);
      layer.current = L.layerGroup().addTo(map.current);
      map.current.on("click", e => pick.current?.(e.latlng.lat, e.latlng.lng));
      map.current.setView([27.7, 85.3], 13);
      fitted.current = 0;
      box.current.dispatchEvent(new Event("pins"));
    });
    return () => {
      gone = true;
      const m = map.current as (LeafletMap & { _animatingZoom?: boolean }) | null;
      map.current = null;
      // Leaflet finishes a zoom a moment later, also on a map that is gone, and then fails with "_leaflet_pos". Tell it there is nothing to finish.
      if (m) { m._animatingZoom = false; m.remove(); }
    };
  }, []);

  useEffect(() => {
    const draw = () => import("leaflet").then(L => {
      if (!map.current || !layer.current) return;
      layer.current.clearLayers();
      for (const a of areas) {
        const style = { color: a.color, weight: 2, fillOpacity: 0.12, dashArray: a.dashed ? "6 6" : undefined };
        if (a.points && a.points.length >= 2) (a.points.length >= 3 ? L.polygon(a.points, style) : L.polyline(a.points, style)).bindTooltip(a.label).addTo(layer.current);
        if (a.center && a.radiusKm) L.circle(a.center, { ...style, radius: a.radiusKm * 1000, fillOpacity: 0.05 }).bindTooltip(a.label).addTo(layer.current);
        for (const pt of a.dashed ? a.points ?? [] : []) L.circleMarker(pt, { radius: 5, color: a.color, fillOpacity: 1 }).addTo(layer.current);
      }
      for (const p of pins) {
        L.marker([p.lat, p.lng], {
          icon: L.divIcon({ className: "pin", html: `<span class="pin-${p.kind}" role="img" aria-label="${p.label.replace(/"/g, "")}">${ICON[p.kind]}</span>`, iconSize: [34, 34], iconAnchor: [17, 17] }),
          title: p.label, zIndexOffset: p.kind === "rider" ? 1000 : 0,
        }).bindTooltip(p.label).addTo(layer.current);
      }
      // Fit the view when the set of pins changes size, not on every rider move, so a customer's zoom isn't undone.
      const key = pins.length + 100 * areas.length;
      if (pins.length && key !== fitted.current) {
        fitted.current = key;
        const b = L.latLngBounds(pins.map(p => [p.lat, p.lng]));
        // Show the whole of every area too, so a customer sees where we deliver.
        for (const a of areas) {
          for (const pt of a.points ?? []) b.extend(pt);
          if (a.center && a.radiusKm) b.extend(L.latLng(a.center).toBounds(a.radiusKm * 2000));
        }
        if (pins.length === 1 && !areas.length) map.current.setView([pins[0].lat, pins[0].lng], 15);
        else map.current.fitBounds(b, { padding: [24, 24], maxZoom: 16 });
      }
    });
    draw();
    const el = box.current;
    el?.addEventListener("pins", draw);
    return () => el?.removeEventListener("pins", draw);
  }, [pins, areas]);

  return <div ref={box} className={`live-map${onPick ? " pickable" : ""}`} style={{ height }} aria-label={label} />;
}
