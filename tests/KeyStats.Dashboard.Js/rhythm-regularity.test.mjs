// Textes de la carte Régularité de la page Rythme (regularityCard, rhythm-regularity.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { regularityCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/rhythm-regularity.js");

test("the note says only text sessions count and old days need a recompute", () => {
  const { note } = regularityCard({ intervals: 0 }, 2000);
  assert.match(note, /Seules les sessions de texte comptent/);
  assert.match(note, /pas celles de code ni les mixtes/);
  assert.match(note, /jusqu'à un recalcul de l'historique depuis le brut/);
});

test("the empty state asks for a text session and leaves out code and mixed", () => {
  const { empty } = regularityCard({ intervals: 0 }, null);
  assert.match(empty, /une session de texte d'au moins 20 enchaînements/);
  assert.match(empty, /les sessions de code et mixtes ne comptent pas/);
});
