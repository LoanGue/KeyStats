// Frise d'une journée de la page Activité : graduations et tableau masqué (activity-day.js).

import assert from "node:assert/strict";
import { test } from "node:test";

const { hourRows, tickMarks } = await import(
  "../../src/KeyStats.Dashboard/wwwroot/js/activity-day.js"
);

const nbsp = String.fromCharCode(0xa0);
const start = Date.UTC(2026, 8, 6, 4);

/**
 * Journée de n minutes dont la première heure locale est first, comme les renvoie l'API :
 * hours[0] tombe toujours à la minute 0 (LocalDayClock.MidnightUtcMs).
 */
function day(n, first) {
  const hours = [];
  for (let m = 0; m < n; m += 60) hours.push({ minute: m, hour: first + m / 60 });
  const keys = new Array(n).fill(0);
  keys[10] = 7;
  keys[65] = 2;
  return {
    startMs: start,
    observedToMs: start + n * 60000,
    keys,
    hours,
    unobserved: [],
  };
}

test("tickMarks keeps the ticks of a day that starts at 0 h", () => {
  const n = 1440;
  assert.deepEqual(
    tickMarks(day(n, 0)).map(([x, hour]) => [Math.round((x * n) / 960), hour]),
    [0, 3, 6, 9, 12, 15, 18, 21].map((hour) => [hour * 60, hour]).concat([[n, 24]]),
  );
});

test("tickMarks starts a day that begins at 1 h with a tick at x = 0", () => {
  // Minuit sauté (America/Santiago, Asia/Beirut) : le jour commence à 1 h et dure 23 h.
  const marks = tickMarks(day(1380, 1));
  assert.deepEqual(marks[0], [0, 1]);
  assert.equal(marks[1][1], 3);
  assert.deepEqual(marks.at(-1), [960, 24]);
});

test("hourRows of a day that begins at 1 h has no 0 h row", () => {
  const rows = hourRows(day(1380, 1));
  assert.equal(rows.length, 23);
  assert.deepEqual(rows[0], [`1${nbsp}h`, "7", "aucun"]);
  assert.deepEqual(rows[1], [`2${nbsp}h`, "2", "aucun"]);
  assert.ok(rows.every(([name]) => !name.startsWith(`0${nbsp}h`) && !name.includes("répétée")));
});
