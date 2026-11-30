// Courbe de progression de la vue d'ensemble (progress.js) : jour par jour par défaut, semaine par semaine en option.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
// Jetons CSS : sans navigateur, des valeurs neutres suffisent.
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.matchMedia = () => ({ matches: false });
const { chartOption, grains, progressKey, renderProgress } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/progress.js");

const day = (iso, realWpm, partial = false) => ({
  day: iso,
  partial,
  writingMs: 3_600_000,
  realWpm,
  accuracy: 0.96,
});
const data = {
  days: [day("2026-11-26", 55), day("2026-11-27", 57, true)],
  weeks: [
    { monday: "2026-11-16", partial: false, writingMs: 0, realWpm: 50 },
    { monday: "2026-11-23", partial: true, writingMs: 0, realWpm: 56 },
  ],
};

test("the curve opens day by day", () => {
  const { section } = renderProgress(data);
  assert.ok(section.find("Progression jour par jour"));
});

test("the weekly button switches the curve to weeks", () => {
  const { section } = renderProgress(data);
  try {
    section.find("Par semaine").dispatch("click");
    assert.ok(section.find("Progression semaine par semaine"));
  } finally {
    // Le pas choisi est gardé par le module : les tests suivants repartent du jour.
    section.find("Par jour").dispatch("click");
  }
});

test("days are ticked by date and the current one is dashed", () => {
  const option = chartOption(data.days, "vitesse", grains.jour);
  assert.deepEqual(option.xAxis.data, ["26 nov.", "27 nov."]);
  assert.deepEqual(option.series[0].data, [55, null]);
  assert.equal(option.series[1].data[1].value, 57);
});

test("a year of days drops the point marks, a month keeps them", () => {
  const days = (n) => Array.from({ length: n }, () => day("2026-11-27", 50));
  const marked = (n) =>
    chartOption(days(n), "vitesse", grains.jour).series[0].showSymbol;
  assert.equal(marked(365), false);
  assert.equal(marked(30), true);
});

test("writing time is plotted in minutes and written like other durations", () => {
  const points = [
    { ...day("2026-11-26", 55), writingMs: 5_400_000 },
    { ...day("2026-11-27", 57), writingMs: 2_520_000 },
  ];
  const option = chartOption(points, "temps", grains.jour);
  assert.deepEqual(option.series[0].data, [90, 42]);
  assert.equal(option.yAxis.name, "min");
  const tick = option.yAxis.axisLabel.formatter;
  assert.equal(tick(0), "0\u00a0min");
  assert.equal(tick(90), "1\u00a0h\u00a030\u00a0min");
  assert.equal(
    option.tooltip.formatter([{ dataIndex: 1 }]),
    "<b>vendredi 27 novembre 2026</b><br>42\u00a0min",
  );
});

test("the speed key gives the day-to-day spread without the current day, and the published mark", () => {
  const days = [
    day("2026-11-25", 50),
    day("2026-11-26", 60),
    day("2026-11-27", 90, true),
  ];
  const key = progressKey(days, "vitesse", grains.jour);
  assert.equal(key.sense, "up");
  assert.equal(key.spread, "±\u00a05,0\u00a0mots/min d'un jour à l'autre");
  assert.equal(key.reference, "51,6\u00a0±\u00a020,2\u00a0mots/min");
});

test("each point weighs its writing time in the spread", () => {
  const days = [
    { ...day("2026-11-25", 50), writingMs: 3 * 3_600_000 },
    day("2026-11-26", 60),
  ];
  const key = progressKey(days, "vitesse", grains.jour);
  assert.equal(key.spread, "±\u00a04,3\u00a0mots/min d'un jour à l'autre");
});

test("accuracy has a weekly spread in points and no published mark", () => {
  const weeks = [
    { monday: "2026-11-09", partial: false, writingMs: 1, accuracy: 0.94 },
    { monday: "2026-11-16", partial: false, writingMs: 1, accuracy: 0.96 },
  ];
  const key = progressKey(weeks, "precision", grains.semaine);
  assert.equal(key.spread, "±\u00a01,0\u00a0pt d'une semaine à l'autre");
  assert.equal(key.reference, undefined);
});

test("writing time has no reading key", () => {
  assert.equal(progressKey(data.days, "temps", grains.jour), null);
  const { section } = renderProgress(data);
  try {
    assert.ok(section.find("↑ plus haut = mieux"));
    section.find("Temps d'écriture").dispatch("click");
    assert.equal(section.find("↑ plus haut = mieux"), null);
  } finally {
    section.find("Vitesse réelle").dispatch("click");
  }
});

test("the spread is computed before the curve rounds each point", () => {
  // Arrondis, 50,0 et 50,5 donneraient ± 0,3 ; les valeurs brutes donnent ± 0,24.
  const days = [day("2026-11-25", 50.04), day("2026-11-26", 50.52)];
  const key = progressKey(days, "vitesse", grains.jour);
  assert.equal(key.spread, "±\u00a00,2\u00a0mots/min d'un jour à l'autre");
});
