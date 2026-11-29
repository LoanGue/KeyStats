// Navigation au clavier dans la matrice des combinaisons (shortcuts-combos.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { moveCell } from "../../src/KeyStats.Dashboard/wwwroot/js/shortcuts-combos.js";

test("arrow keys move one cell and stop at the edges", () => {
  assert.deepEqual(moveCell([1, 1], "ArrowRight", 3, 4), [1, 2]);
  assert.deepEqual(moveCell([1, 1], "ArrowDown", 3, 4), [2, 1]);
  assert.deepEqual(moveCell([0, 0], "ArrowLeft", 3, 4), [0, 0]);
  assert.deepEqual(moveCell([0, 0], "ArrowUp", 3, 4), [0, 0]);
  assert.deepEqual(moveCell([2, 3], "ArrowRight", 3, 4), [2, 3]);
  assert.deepEqual(moveCell([2, 3], "ArrowDown", 3, 4), [2, 3]);
});

test("Home and End go to the ends of the row", () => {
  assert.deepEqual(moveCell([1, 2], "Home", 3, 4), [1, 0]);
  assert.deepEqual(moveCell([1, 0], "End", 3, 4), [1, 3]);
});

test("other keys leave the focus alone", () => {
  assert.equal(moveCell([1, 1], "Tab", 3, 4), null);
  assert.equal(moveCell([1, 1], "a", 3, 4), null);
});
