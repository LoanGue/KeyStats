// Carte de chaleur du clavier (keyboard-heatmap.js) : échelle logarithmique et touches rares hors échelle.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { heatLegend, leveller, valuesOf } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/keyboard-heatmap.js");
const { measures, minPresses, prepare } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/keyboard-measures.js");

test("on the log scale, 10 % sits well above 1 % even with a 100 % key", () => {
  const level = leveller([0.01, 0.02, 0.1, 1], false);
  assert.equal(level(0.01), 1);
  assert.equal(level(0.1), 3);
  assert.equal(level(1), 5);
});

test("a zero rate takes the lowest level and a missing value none", () => {
  const level = leveller([0, 0.01, 0.1], false);
  assert.equal(level(0), 1);
  assert.equal(level(null), 0);
});

test("the press count keeps its square-root scale from zero", () => {
  const level = leveller([0, 100, 400], true);
  assert.equal(level(0), 0);
  assert.equal(level(100), 3);
  assert.equal(level(400), 5);
});

const data = (keys) => prepare({ presses: 1000, keys });

test("a key under the press threshold keeps its value but leaves the scale", () => {
  const values = valuesOf(
    data([
      { code: 2, presses: minPresses - 1, errorRate: 1 },
      { code: 16, presses: minPresses, errorRate: 0.02 },
    ]),
    measures.faute,
  );
  assert.deepEqual(values.get(2), {
    value: 1,
    presses: minPresses - 1,
    scaled: false,
  });
  assert.equal(values.get(16).scaled, true);
});

test("the press count keeps every key on the scale", () => {
  const values = valuesOf(data([{ code: 2, presses: 3 }]), measures.appuis);
  assert.equal(values.get(2).scaled, true);
});

test("a rare key does not move the mean delay behind the slowness", () => {
  const prepared = data([
    { code: 2, presses: 3, delayMs: 900 },
    { code: 16, presses: minPresses, delayMs: 200 },
  ]);
  assert.equal(prepared.meanDelay, 200);
});

test("the legend names the log scale and the press threshold", () => {
  const legend = heatLegend("faute");
  assert.ok(legend.find("Taux de faute, échelle logarithmique"));
  assert.ok(legend.find(`aucune mesure ou moins de ${minPresses} appuis`));
});

test("the press count legend keeps its former wording", () => {
  const legend = heatLegend("appuis");
  assert.ok(legend.find("Nombre d'appuis"));
  assert.ok(legend.find("aucun appui"));
});

test("only the hold measure has a reading key, with the middle half of the writing presses", () => {
  const key = measures.duree.key({ holdQ1Ms: 67.1, holdQ3Ms: 130.2 });
  assert.equal(
    key.spread,
    `la moitié des appuis des touches qui écrivent entre ${measures.duree.text(67.1)} et ${measures.duree.text(130.2)}`,
  );
  assert.equal(
    key.reference,
    "116\u00a0±\u00a024\u00a0ms en moyenne par personne",
  );
  assert.equal(
    measures.duree.key({ holdQ1Ms: null, holdQ3Ms: null }).spread,
    null,
  );
  const keyed = Object.keys(measures).filter((id) => measures[id].key);
  assert.deepEqual(keyed, ["duree"]);
});
