/** Two short beeps through the browser, for a new ticket or food that is ready. No sound files, nothing to install. */
export function beep() {
  try {
    const ctx = new AudioContext();
    [0, 0.18].forEach(t => { const o = ctx.createOscillator(), g = ctx.createGain(); o.frequency.value = 880; g.gain.value = 0.15;
      o.connect(g); g.connect(ctx.destination); o.start(ctx.currentTime + t); o.stop(ctx.currentTime + t + 0.12); });
  } catch { /* no sound on this device */ }
}
