"use client";
import { useEffect, useRef } from "react";
import type { Map as LeafletMap, LayerGroup } from "leaflet";
import "leaflet/dist/leaflet.css";

export type MapPin = { lat: number; lng: number; kind: "outlet" | "rider" | "drop"; label: string };

const ICON: Record<MapPin["kind"], string> = { outlet: "🍲", rider: "🛵", drop: "🏠" };

/**
 * OpenStreetMap with emoji pins. Tiles come from tile.openstreetmap.org, which is fine for light use;
 * set NEXT_PUBLIC_MAP_TILES to a paid tile service's URL template for heavy traffic.
 */
export function LiveMap({ pins, height = 260 }: { pins: MapPin[]; height?: number }) {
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
      map.current.setView([27.7, 85.3], 13);
      fitted.current = 0;
      box.current.dispatchEvent(new Event("pins"));
    });
    return () => { gone = true; map.current?.remove(); map.current = null; };
  }, []);

  useEffect(() => {
    const draw = () => import("leaflet").then(L => {
      if (!map.current || !layer.current) return;
      layer.current.clearLayers();
      for (const p of pins) {
        L.marker([p.lat, p.lng], {
          icon: L.divIcon({ className: "pin", html: `<span class="pin-${p.kind}" role="img" aria-label="${p.label.replace(/"/g, "")}">${ICON[p.kind]}</span>`, iconSize: [34, 34], iconAnchor: [17, 17] }),
          title: p.label, zIndexOffset: p.kind === "rider" ? 1000 : 0,
        }).bindTooltip(p.label).addTo(layer.current);
      }
      // Fit the view when the set of pins changes size, not on every rider move, so a customer's zoom isn't undone.
      if (pins.length && pins.length !== fitted.current) {
        fitted.current = pins.length;
        if (pins.length === 1) map.current.setView([pins[0].lat, pins[0].lng], 15);
        else map.current.fitBounds(L.latLngBounds(pins.map(p => [p.lat, p.lng])), { padding: [36, 36], maxZoom: 16 });
      }
    });
    draw();
    const el = box.current;
    el?.addEventListener("pins", draw);
    return () => el?.removeEventListener("pins", draw);
  }, [pins]);

  return <div ref={box} className="live-map" style={{ height }} aria-label="Delivery map" />;
}
