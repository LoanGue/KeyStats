// Précision sous le nombre de touches de la vue d'ensemble (keysNote, overview.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { keysNote, renderFigures } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/overview.js");

test("a kind filter says only keystrokes in sessions count", () => {
  assert.equal(
    keysNote({ kind: "prose" }),
    "appuis dans les sessions de cette nature",
  );
});

test("without a kind filter the note stays plain", () => {
  assert.equal(keysNote({}), "appuis");
  assert.equal(keysNote({ app: "3" }), "appuis");
  assert.equal(keysNote({ device: "2" }), "appuis");
});

const totals = {
  keys: 1000,
  sessions: 3,
  words: 200,
  writingMs: 600000,
  realWpm: 57,
  accuracy: 0.962,
};
const keys = (spread) =>
  renderFigures({ current: totals, previous: null, spread }, {})
    .all("p")
    .map((p) => p.children.map((c) => c.textContent));

test("speed and accuracy carry a reading key, the volumes none", () => {
  const [speed, accuracy] = keys({ realWpmSd: 9.6, accuracySd: 0.021 });
  assert.deepEqual(speed, [
    "↑ plus haut = mieux",
    "± 10 mots/min d'une session à l'autre",
    "Repère publié : 51,6 ± 20,2 mots/min",
  ]);
  // Pas de repère publié pour la précision : l'étude mesure les fautes laissées, pas celles reprises.
  assert.deepEqual(accuracy, [
    "↑ plus haut = mieux",
    "± 2,1 pt d'une session de texte à l'autre",
  ]);
});

test("without two sessions to compare, the spread is left out", () => {
  const [speed, accuracy] = keys({ realWpmSd: null, accuracySd: null });
  assert.equal(speed.length, 2);
  assert.deepEqual(accuracy, ["↑ plus haut = mieux"]);
});
