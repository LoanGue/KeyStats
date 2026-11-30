// Détail d'une touche (keyboard-detail.js) : appuis selon l'heure de la journée, lissés sur la période.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.matchMedia = () => ({ matches: false });
const { density, detailCard, hourRows, rate } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/keyboard-detail.js");

const sum = (points) => points.slice(0, -1).reduce((s, [, v]) => s + v, 0);

test("the density keeps the presses: its area is the daily mean", () => {
  // 600 appuis à 10 h sur 3 jours : 200 par jour, soit une aire de 200 en appuis à l'heure sur 5 minutes.
  const points = density([{ minute: 600, presses: 600 }], 3);
  assert.equal(points.length, 289);
  assert.equal(points[0][0], 0);
  assert.equal(points[288][0], 1440);
  assert.ok(Math.abs((sum(points) * 5) / 60 - 200) < 0.5);
  const peak = points.reduce((a, b) => (b[1] > a[1] ? b : a));
  assert.equal(peak[0], 600);
});

test("the density wraps around midnight", () => {
  const points = density([{ minute: 1435, presses: 10 }], 1);
  assert.ok(points[1][1] > 0);
  assert.equal(points[0][1], points[288][1]);
  assert.equal(points[144][1], 0);
});

test("the tooltip rate rounds to whole presses", () => {
  assert.equal(rate(0.2), "moins d'un appui à l'heure");
  assert.equal(rate(1.2), "environ 1 appui à l'heure");
  assert.equal(rate(41.6), "environ 42 appuis à l'heure");
});

test("hourRows sums the period hour by hour", () => {
  const rows = hourRows([
    { minute: 0, presses: 2 },
    { minute: 59, presses: 3 },
    { minute: 1439, presses: 1 },
  ]);
  assert.deepEqual(rows, [
    ["0 h – 1 h", "5"],
    ["23 h – 24 h", "1"],
  ]);
});

const k = { code: 18, shown: "e" };
const data = { byCode: new Map([[18, { presses: 50 }]]), total: 100 };

test("the card names the days the mean is taken over", () => {
  const card = detailCard(k, "E", data, {
    code: 18,
    days: 4,
    minutes: [{ minute: 600, presses: 50 }],
  });
  assert.match(card.label, /moyenne des 4 jours où elle a servi/);
  assert.deepEqual(card.headers, ["Heure", "Appuis sur la période"]);
  assert.equal(card.option.series[0].data.length, 289);
});

test("a key unused over the period has no curve", () => {
  const card = detailCard(k, "E", data, { code: 18, days: 0, minutes: [] });
  assert.equal(card.option, undefined);
  assert.ok(card.body.find("Cette touche n'a pas servi sur la période."));
});
