// Touches du curseur de la frise et plafond du tableau masqué (detail-timeline.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import {
  keyTarget,
  onWindowChange,
  tableRows,
} from "../../src/KeyStats.Dashboard/wwwroot/js/detail-timeline.js";

// Un appui toutes les 100 ms : 0, 100, …, 900.
const presses = Array.from({ length: 10 }, (_, i) => ({ downMs: i * 100 }));

test("left, right, up and down move one press, up and down as aliases", () => {
  assert.equal(keyTarget(presses, 4, "ArrowRight", 250), 5);
  assert.equal(keyTarget(presses, 4, "ArrowUp", 250), 5);
  assert.equal(keyTarget(presses, 4, "ArrowLeft", 250), 3);
  assert.equal(keyTarget(presses, 4, "ArrowDown", 250), 3);
});

test("Home and End go to the first and last press", () => {
  assert.equal(keyTarget(presses, 4, "Home", 250), 0);
  assert.equal(keyTarget(presses, 4, "End", 250), 9);
});

test("PageUp and PageDown move by one window of time", () => {
  assert.equal(keyTarget(presses, 4, "PageUp", 250), 7);
  assert.equal(keyTarget(presses, 4, "PageDown", 250), 1);
  assert.equal(keyTarget(presses, 8, "PageUp", 250), 9);
  assert.equal(keyTarget(presses, 1, "PageDown", 250), 0);
});

test("other keys are not handled", () => {
  assert.equal(keyTarget(presses, 4, "Tab", 250), null);
  assert.equal(keyTarget(presses, 4, "a", 250), null);
  assert.equal(keyTarget([], 0, "ArrowRight", 250), null);
});

test("the hidden table keeps at most the cap and says how many are left out", () => {
  const shown = Array.from({ length: 450 }, (_, i) => i);
  const { rows, left } = tableRows(shown, 200);
  assert.equal(rows.length, 200);
  assert.equal(rows[0], 0);
  assert.equal(left, 250);
  assert.deepEqual(tableRows([3, 4], 200), { rows: [3, 4], cap: 200, left: 0 });
});

test("the hidden table is refilled only when the shown window changes", () => {
  const calls = [];
  const fill = onWindowChange((from, span, shown) =>
    calls.push([from, span, shown]),
  );
  fill(0, 1000, [0, 1]);
  fill(0, 1000, [0, 1]); // seul l'appui choisi a bougé
  fill(200, 1000, [2, 3]);
  fill(200, 500, [2]);
  assert.deepEqual(calls, [
    [0, 1000, [0, 1]],
    [200, 1000, [2, 3]],
    [200, 500, [2]],
  ]);
});
