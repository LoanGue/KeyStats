// Page Clavier (keyboard.js) : la carte de chaleur et sa clé de lecture selon la mesure choisie.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { heatCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/keyboard.js");
const { prepare } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/keyboard-measures.js");

const data = prepare({
  from: "2026-11-21",
  to: "2026-11-27",
  presses: 300,
  keys: [
    { code: 0x12, presses: 300, errorRate: 0.02, holdMs: 90, delayMs: 200 },
  ],
  digits: [],
  holdQ1Ms: 67.1,
  holdQ3Ms: 130.2,
});

const reference =
  "Repère publié : 116\u00a0±\u00a024\u00a0ms en moyenne par personne";

test("the heat map shows the hold reading key only on hold time", () => {
  const card = heatCard(data, { selected: null }, () => {});
  assert.equal(card.find(reference), null);
  card.find("Durée d'appui").dispatch("click");
  assert.ok(card.find(reference));
  card.find("Appuis").dispatch("click");
  assert.equal(card.find(reference), null);
});
