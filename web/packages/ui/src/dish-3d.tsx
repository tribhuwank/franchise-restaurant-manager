// eslint-disable-next-line @typescript-eslint/triple-slash-reference
/// <reference path="./model-viewer.d.ts" />
"use client";
import { useEffect, useState, type ReactNode } from "react";

/**
 * A dish in 3D with Google's model-viewer. On Android (Scene Viewer / WebXR) and iPhone (Quick Look, which model-viewer
 * converts the .glb for), the AR button places it life-size on the table through the camera. ar-scale="fixed" keeps real size.
 */
export function Dish3D({ src, alt, height = 320, children }: { src: string; alt: string; height?: number; children?: ReactNode }) {
  const [ready, setReady] = useState(false);
  useEffect(() => { import("@google/model-viewer").then(() => setReady(true)).catch(() => setReady(false)); }, []);
  if (!ready) return <div className="dish-3d" style={{ height }} aria-busy="true"><span className="muted">Loading the 3D dish…</span></div>;
  return (
    <model-viewer className="dish-3d" style={{ height }} src={src} alt={alt} ar="" ar-modes="webxr scene-viewer quick-look" ar-scale="fixed"
      ar-placement="floor" camera-controls="" auto-rotate="" shadow-intensity="1" touch-action="pan-y">
      {children}
    </model-viewer>
  );
}
