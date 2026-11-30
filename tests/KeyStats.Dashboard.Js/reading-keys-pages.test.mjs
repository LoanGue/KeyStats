// Clés de lecture des pages Vitesse, Fautes et Rythme : sens, dispersion propre, repère publié.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.matchMedia = () => ({ matches: false });
const js = "../../src/KeyStats.Dashboard/wwwroot/js/";
const { chartCard } = await import(`${js}chart-card.js`);
const { distributionCard } = await import(`${js}speed-distribution.js`);
const { quantile } = await import(`${js}speed-stats.js`);
const { accuracyCard } = await import(`${js}typos-text.js`);
const { holdCard } = await import(`${js}rhythm-hold.js`);
const { regularityCard } = await import(`${js}rhythm-regularity.js`);

// Le faux DOM ne concatène pas le texte des enfants : on le rassemble ici.
const deep = (node) =>
  typeof node === "string"
    ? node
    : (node.textContent ?? "") + node.children.map(deep).join(" ");
const text = (node) => deep(node).replace(/\s+/g, " ");

test("quantile interpolates between the two nearest values", () => {
  assert.equal(quantile([40, 10, 30, 20], 0.5), 25);
  assert.equal(quantile([10, 20, 30, 40, 50], 0.25), 20);
  assert.equal(quantile([7], 0.75), 7);
});

test("the speed distribution gives its quartiles and the published reference", () => {
  const sessions = [30, 40, 50, 60, 70].map((realWpm) => ({
    realWpm,
    peakWpm: null,
    startMs: 0,
    durationMs: 60_000,
  }));
  const { key } = distributionCard(sessions);
  assert.equal(key.sense, "up");
  assert.match(text(key.spread), /entre 40 et 60 mots\/min/);
  assert.match(text(key.reference), /51,6 ± 20,2 mots\/min/);
});

test("the accuracy spread weighs each day by its typed characters, with no reference", () => {
  const { key } = accuracyCard({
    accuracy: 0.925,
    days: [
      { day: "2026-11-01", typed: 300, accuracy: 0.9 },
      { day: "2026-11-02", typed: 100, accuracy: 1 },
      { day: "2026-11-03", typed: 0, accuracy: null },
    ],
  });
  // Moyenne pondérée 0,925 ; variance (300·0,025² + 100·0,075²) / 400 = 0,001875.
  assert.match(text(key.spread), /± 4,3 pt d'un jour à l'autre/);
  assert.equal(key.reference, undefined);
});

test("the hold card cites the per-person reference and the user's quartiles", () => {
  const hold = { medianMs: 90, q1Ms: 70, q3Ms: 120, bins: [] };
  // Les deux bornes passent par le même format, même quand la seconde dépasse une seconde.
  const long = holdCard({ ...hold, q1Ms: 850, q3Ms: 1100 }, 0, 0);
  assert.match(text(long.key.spread), /entre 850 ms et 1,1 s/);
  const spec = holdCard(hold, 1000, 250);
  assert.match(text(spec.key.spread), /entre 70 ms et 120 ms/);
  assert.match(text(spec.key.reference), /116 ± 24 ms en moyenne par personne/);
  assert.match(text(spec.after), /Repère publié : 25 ± 17 %/);
  assert.equal(holdCard({ ...hold, q1Ms: null }, 0, 0).key.spread, null);
});

test("a chart card writes its reading key unless empty, and the regularity figures say lower is better", () => {
  const key = { sense: "up", spread: "± 1 pt" };
  assert.match(
    text(chartCard({ title: "Carte", key }).section),
    /↑ plus haut = mieux ± 1 pt/,
  );
  const empty = chartCard({ title: "Carte", key, empty: "Rien" }).section;
  assert.doesNotMatch(text(empty), /plus haut/);
  const { aside } = regularityCard(
    {
      intervals: 100,
      hitches: 10,
      wordStarts: 20,
      hesitations: 4,
      spread: 0.3,
      days: [],
    },
    2000,
  );
  assert.match(text(aside), /plus bas = mieux, pour les trois/);
});
