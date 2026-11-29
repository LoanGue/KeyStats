// Carte « Manière d'effacer » de la page Fautes (deletionCard, typos-cost.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { deletionCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/typos-cost.js");

const deletion = (wordUnknown) => ({
  presses: 600,
  held: 200,
  word: 200,
  wordPresses: 40,
  wordUnknown,
});

test("presses on an unknown buffer show under the Ctrl+Backspace line", () => {
  const card = deletionCard(deletion(42));
  const ctrl = card.body.find("Ctrl + Retour arrière ").parent;
  assert.equal(
    ctrl.children.at(-1).textContent,
    "+ 42 appuis sur un texte inconnu, hors de la part",
  );
  assert.match(card.note, /n'entrent pas dans ces parts\.$/);
  // Les parts restent celles des caractères connus : 200 sur 1 000.
  assert.match(ctrl.children[0].children[0].textContent, /^20,0\s%$/);
});

test("a single press is singular", () => {
  const card = deletionCard(deletion(1));
  const ctrl = card.body.find("Ctrl + Retour arrière ").parent;
  assert.equal(
    ctrl.children.at(-1).textContent,
    "+ 1 appui sur un texte inconnu, hors de la part",
  );
});

test("without unknown presses the card says nothing about them", () => {
  for (const unknown of [0, undefined]) {
    const card = deletionCard(deletion(unknown));
    assert.doesNotMatch(card.note, /inconnu/);
    const ctrl = card.body.find("Ctrl + Retour arrière ").parent;
    assert.equal(ctrl.children.length, 2);
  }
});

test("only unknown presses give an empty card that still counts them", () => {
  const none = { presses: 0, held: 0, word: 0, wordPresses: 0 };
  const card = deletionCard({ ...none, wordUnknown: 3 });
  assert.equal(
    card.empty,
    "Aucun effacement mesuré sur cette période. Ctrl + Retour arrière : 3 appuis sur un texte inconnu.",
  );
  assert.equal(
    deletionCard({ ...none, wordUnknown: 0 }).empty,
    "Aucun effacement sur cette période.",
  );
});
