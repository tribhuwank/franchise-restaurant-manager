"use client";
import { useEffect, useState } from "react";
import { frames, paint, SCENES, scenesFor, SHEET, TURN_MS, type Layer, type SceneName } from "@/lib/cook-scenes";
import type { Track } from "@/lib/shop";

const name = (scene: SceneName, i: number) => `cook-${scene}-${i}`;
/** The scene's movements as CSS. People who ask for less motion get the drawing standing still (shop.css). */
const css = (scene: SceneName) => SCENES[scene].map((l, i) => l.motion ? `@keyframes ${name(scene, i)}{${frames(l.motion).map(f =>
  `${+(f.t * 100).toFixed(3)}%{transform:translate(${f.x}px,${f.y}px) rotate(${f.turn}deg) scale(${f.size});opacity:${f.fade}}`).join("")}}` : "").join("");

function Moving({ layer, id }: { layer: Layer; id: string }) {
  const m = layer.motion;
  return <g dangerouslySetInnerHTML={{ __html: paint(layer.svg, "var(--red)") }} style={m && {
    animation: `${id} ${m.ms}ms linear infinite`, transformBox: "view-box", transformOrigin: `${m.at?.[0] ?? 0}px ${m.at?.[1] ?? 0}px` }} />;
}

/** A small cartoon of the step the order is at. Only for the eye: the heading and the list of steps say the same in words. */
export function CookCartoon({ order }: { order: Track }) {
  const scenes = scenesFor(order);
  const [turn, setTurn] = useState(0);
  const many = scenes.length > 1;
  useEffect(() => {
    if (!many || window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    const id = setInterval(() => setTurn(n => n + 1), TURN_MS);
    return () => clearInterval(id);
  }, [many]);
  if (scenes.length === 0) return null;
  const scene = scenes[turn % scenes.length];
  return (
    <svg key={scene} className="cook-cartoon" viewBox={`0 0 ${SHEET.width} ${SHEET.height}`} aria-hidden="true">
      <style>{css(scene)}</style>
      {SCENES[scene].map((l, i) => <Moving key={i} layer={l} id={name(scene, i)} />)}
    </svg>
  );
}
