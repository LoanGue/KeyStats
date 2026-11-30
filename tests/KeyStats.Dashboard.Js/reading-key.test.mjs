// Clé de lecture des chiffres clés (reading-key.js) : sens, dispersion, repère publié cité.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { SOURCE, readingKey, sd } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/reading-key.js");

const lines = (node) => node.children.map((c) => c.textContent);

test("a reading key writes the sense, the spread and the reference", () => {
  const key = readingKey({
    sense: "up",
    spread: "± 9 mots/min",
    reference: "51,6 ± 20,2 mots/min",
  });
  assert.deepEqual(lines(key), [
    "↑ plus haut = mieux",
    "± 9 mots/min",
    "Repère publié : 51,6 ± 20,2 mots/min",
  ]);
  const ref = key.children[2];
  assert.equal(ref.title, SOURCE);
  assert.match(ref.children.at(-1).textContent, /Dhakal et al\., CHI 2018/);
});

test("a missing part is left out and a free sense is written as given", () => {
  assert.deepEqual(lines(readingKey({ sense: "down" })), [
    "↓ plus bas = mieux",
  ]);
  assert.deepEqual(lines(readingKey({ sense: "repère, pas un objectif" })), [
    "repère, pas un objectif",
  ]);
});

test("sd weighs each value like the mean it surrounds, null under two values", () => {
  assert.equal(sd([2, 4, 4, 4, 5, 5, 7, 9]), 2);
  assert.equal(sd([0, 1], [3, 1]), Math.sqrt(0.1875));
  assert.equal(sd([3]), null);
  assert.equal(sd([1, 2], [0, 0]), null);
});
