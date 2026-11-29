// Frise d'une journée de la page Activité : graduations et tableau masqué (activity-day.js).

import assert from "node:assert/strict";
import { test } from "node:test";

// Fuseau fixé avant tout calcul de date : le début de la frise se lit à l'heure locale.
process.env.TZ = "UTC";
const { hourRows, tickMarks } = await import(
  "../../src/KeyStats.Dashboard/wwwroot/js/activity-day.js"
);

const h = " h";
const start = Date.UTC(2026, 8, 5, 23, 30);

/** Journée de n minutes dont la première heure entière tombe à la minute first. */
function day(n, first) {
  const hours = [];
  for (let m = first; m < n; m += 60)
    hours.push({ minute: m, hour: (m - first) / 60 });
  const keys = new Array(n).fill(0);
  keys[10] = 7;
  keys[first + 5] = 2;
  return {
    startMs: start,
    observedToMs: start + n * 60000,
    keys,
    hours,
    unobserved: [],
  };
}

test("tickMarks starts the strip with a tick at x = 0", () => {
  const marks = tickMarks(day(1440, 30));
  assert.deepEqual(marks[0], [0, `23${h} 30`]);
  // « 0 h », une demi-heure après, chevaucherait le libellé du début : la graduation suivante est 3 h.
  assert.equal(marks[1][1], `3${h}`);
  assert.deepEqual(marks.at(-1), [960, `24${h}`]);
});

test("tickMarks keeps a whole first hour as the start tick", () => {
  const marks = tickMarks(day(1440, 0));
  assert.equal(marks[0][0], 0);
  assert.equal(marks.filter(([x]) => x === 0).length, 1);
});

test("hourRows covers the minutes before the first whole hour", () => {
  const rows = hourRows(day(1440, 30));
  assert.deepEqual(rows[0], [`23${h} 30`, "7", "aucun"]);
  assert.deepEqual(rows[1], [`0${h}`, "2", "aucun"]);
  assert.equal(rows.length, 25);
});

test("tickMarks labels a start on a whole hour that is not a third hour", () => {
  // Minuit sauté (America/Santiago) : le jour commence à 1 h.
  const d = day(1380, 0);
  d.hours = d.hours.map((m) => ({ ...m, hour: m.hour + 1 }));
  const marks = tickMarks(d);
  assert.deepEqual(marks[0], [0, `1${h}`]);
  assert.equal(marks[1][1], `3${h}`);
});
