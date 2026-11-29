// Nuage « Vitesse en fonction de la précision » (speed-sessions.js) : la précision ne dépasse pas 100 %.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
// Jetons CSS et préférence de mouvement : sans navigateur, des valeurs neutres suffisent.
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.matchMedia = () => ({ matches: false });
const { accuracyCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/speed-sessions.js");

const session = (accuracy, realWpm) => ({
  accuracy,
  realWpm,
  startMs: 0,
  durationMs: 60_000,
});

test("the accuracy axis stops at 100 % with a session at 100 %", () => {
  const card = accuracyCard([session(1, 60), session(0.97, 55)]);
  assert.equal(card.option.xAxis.max, 100);
  assert.equal(card.option.xAxis.scale, true);
  assert.equal(card.option.xAxis.min, undefined);
});

test("a session at 100 % falls in the last band, 99 to 100 %", () => {
  const card = accuracyCard([session(1, 60), session(0.995, 50)]);
  assert.deepEqual(
    card.rows.map((r) => r[0]),
    ["99 à 100 %"],
  );
});
