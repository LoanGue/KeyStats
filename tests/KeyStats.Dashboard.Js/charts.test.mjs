// Calculs purs des graphiques : médiane, tranches de vitesse, cases d'histogramme, semaines ISO.

import assert from "node:assert/strict";
import { test } from "node:test";
import { trimBins } from "../../src/KeyStats.Dashboard/wwwroot/js/bins.js";
import { isoWeek } from "../../src/KeyStats.Dashboard/wwwroot/js/format.js";
import {
  median,
  speedBins,
} from "../../src/KeyStats.Dashboard/wwwroot/js/speed-sessions.js";

test("median of an odd and an even count, without sorting the input", () => {
  const values = [9, 1, 5];
  assert.equal(median(values), 5);
  assert.deepEqual(values, [9, 1, 5]);
  assert.equal(median([4, 1, 3, 2]), 2.5);
  assert.equal(median([7]), 7);
});

test("speedBins counts sessions from the slowest to the fastest bin", () => {
  assert.deepEqual(speedBins([41, 44, 52, 60], 5), {
    lo: 40,
    counts: [2, 0, 1, 0, 1],
  });
});

test("speedBins puts a speed on a bin edge in the bin it starts", () => {
  assert.deepEqual(speedBins([45, 50], 5), { lo: 45, counts: [1, 1] });
  assert.deepEqual(speedBins([42], 5), { lo: 40, counts: [1] });
});

test("trimBins keeps the bins from the first to the last non-empty one", () => {
  const bins = [0, 2, 0, 3, 0].map((count, i) => ({ fromMs: i, count }));
  assert.deepEqual(
    trimBins(bins).map((b) => b.count),
    [2, 0, 3],
  );
  assert.deepEqual(trimBins([{ fromMs: 0, count: 0 }]), []);
});

test("isoWeek numbers the Monday's week, across a year boundary", () => {
  assert.equal(isoWeek("2026-11-23"), 48);
  assert.equal(isoWeek("2024-12-30"), 1);
  assert.equal(isoWeek("2020-12-28"), 53);
});
