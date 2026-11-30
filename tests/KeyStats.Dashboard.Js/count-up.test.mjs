// Chiffres clés qui montent jusqu'à leur valeur (count-up.js) : écriture française gardée, texte final exact.

import assert from "node:assert/strict";
import { test } from "node:test";

import {
  COUNT_MS,
  countUp,
  counter,
} from "../../src/KeyStats.Dashboard/wwwroot/js/count-up.js";

const NNBSP = "\u202f";
const NBSP = "\u00a0";

test("a grouped number counts with its grouping and ends on the exact text", () => {
  const at = counter(`12${NNBSP}345`);
  assert.equal(at(0), "0");
  assert.equal(at(0.5), `6${NNBSP}172`);
  assert.equal(at(1), `12${NNBSP}345`);
});

test("decimals and units stay as written, never above the final value", () => {
  const at = counter(`96,1${NNBSP}%`);
  assert.equal(at(0), `0,0${NNBSP}%`);
  assert.equal(at(0.999), `96,0${NNBSP}%`);
  assert.equal(at(1), `96,1${NNBSP}%`);
  assert.equal(counter("1234")(0.5), "617");
});

test("a duration counts in minutes, hours appearing past 60", () => {
  const at = counter(`1${NBSP}h${NBSP}24${NBSP}min`);
  assert.equal(at(0), `0${NBSP}min`);
  assert.equal(at(0.5), `42${NBSP}min`);
  assert.equal(at(0.999), `1${NBSP}h${NBSP}23${NBSP}min`);
  assert.equal(counter(`3${NBSP}h`)(0.5), `1${NBSP}h${NBSP}30${NBSP}min`);
});

test("a text without a number is not counted", () => {
  assert.equal(counter("—"), null);
  assert.equal(counter("moins d'une minute"), null);
});

/** Racine réduite à ce que countUp lit : des chiffres clés et leurs nœuds de texte. */
function fakeRoot(...texts) {
  const nodes = texts.map((data) => ({ nodeType: 3, data }));
  const unit = { nodeType: 1 };
  return {
    nodes,
    querySelectorAll: () => nodes.map((n) => ({ childNodes: [n, unit] })),
  };
}

/** Images d'animation à la demande : tick(ms) avance l'horloge et joue les images en attente. */
function frames(t) {
  // Absente de Node : une version vide suffit, remplacée le temps du test.
  globalThis.requestAnimationFrame ??= () => {};
  const queue = [];
  let now = 0;
  t.mock.method(globalThis, "requestAnimationFrame", (f) => queue.push(f));
  t.mock.method(performance, "now", () => now);
  return (ms) => {
    now = ms;
    queue.splice(0).forEach((f) => f(now));
  };
}

test("countUp starts from zero and lands on the exact text", (t) => {
  const tick = frames(t);
  const root = fakeRoot(`57`, `7${NBSP}h${NBSP}36${NBSP}min`);
  countUp(root);
  assert.deepEqual(
    root.nodes.map((n) => n.data),
    ["0", `0${NBSP}min`],
  );
  tick(COUNT_MS / 2);
  const [half] = root.nodes.map((n) => Number(n.data));
  assert.ok(half > 28 && half < 57, `${half} after half the time`);
  tick(COUNT_MS);
  assert.deepEqual(
    root.nodes.map((n) => n.data),
    ["57", `7${NBSP}h${NBSP}36${NBSP}min`],
  );
});

test("a count restarted mid-way still ends on the first final text", (t) => {
  const tick = frames(t);
  const root = fakeRoot("200");
  countUp(root);
  tick(COUNT_MS / 4);
  countUp(root);
  tick(COUNT_MS / 2);
  tick(COUNT_MS * 2);
  assert.equal(root.nodes[0].data, "200");
});

test("nothing moves under prefers-reduced-motion: reduce", (t) => {
  globalThis.matchMedia ??= () => ({ matches: false });
  t.mock.method(globalThis, "matchMedia", () => ({ matches: true }));
  const root = fakeRoot("57");
  countUp(root);
  assert.equal(root.nodes[0].data, "57");
});
