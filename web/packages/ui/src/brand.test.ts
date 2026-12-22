import assert from "node:assert/strict";
import { test } from "node:test";
import { brandText, emblem, MAIN_NAME, checks, contrast, cssVars, mix, PRESETS } from "./brand.ts";

test("contrast follows WCAG", () => {
  assert.equal(Math.round(contrast("#ffffff", "#000000")), 21);
  assert.equal(contrast("#777777", "#777777"), 1);
});

test("mix blends between two colours", () => {
  assert.equal(mix("#000000", "#ffffff", 0.5), "#808080");
  assert.equal(mix("#f2621c", "#f2621c", 0.3), "#f2621c");
});

test("another restaurant's name replaces ours in every language", () => {
  assert.equal(brandText("Nepali Grains wallet", "Momo House"), "Momo House wallet");
  assert.equal(brandText("नेपाली ग्रेन्स वालेट", "Momo House"), "Momo House वालेट");
  assert.equal(brandText("नेपाली ग्रेन्स वालेट", MAIN_NAME), "नेपाली ग्रेन्स वालेट");
});

test("a restaurant without a logo gets its first letter, ours keeps the emblem", () => {
  assert.equal(emblem(null), "/emblem.png");
  assert.equal(emblem({ name: MAIN_NAME, primary: "#f2621c" }), "/emblem.png");
  assert.match(decodeURIComponent(emblem({ name: "momo house", primary: "#1d5fa8" })), />M</);
  assert.ok(!emblem({ name: "<x", primary: "#1d5fa8" }).includes('"'));
});

test("every preset passes the button check", () => {
  for (const p of PRESETS) assert.ok(checks(p)[0].ratio >= 3, p.name);
});

test("worked-out text colours stay readable in light and dark", () => {
  for (const p of PRESETS) {
    const v = cssVars({ ...p, mode: "system" });
    const [light, dark] = v["--deep"].replace(/light-dark\(|\)/g, "").split(", ");
    assert.ok(contrast(light, "#ffffff") >= 4.5, `${p.name} deep on white`);
    assert.ok(contrast(dark, "#1c1917") >= 4.5, `${p.name} deep on dark`);
    assert.equal(cssVars({ ...p, mode: "dark" })["color-scheme"], "dark");
  }
});
