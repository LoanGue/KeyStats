// Transitions de la vue (motion.js) : classes posées sur la vue et rang des cartes.

import assert from "node:assert/strict";
import { test } from "node:test";

import { COUNTED } from "../../src/KeyStats.Dashboard/wwwroot/js/count-up.js";
import {
  ENTRANCE_MS,
  MAX_STAGGER,
  markRefreshing,
  playEntrance,
} from "../../src/KeyStats.Dashboard/wwwroot/js/motion.js";

/** Vue réduite à ce que motion.js lit : ses classes, ses cartes et ses chiffres clés. */
function fakeView(cardCount, figures = []) {
  const classes = new Set(["view"]);
  const cards = Array.from({ length: cardCount }, () => {
    const props = {};
    return { props, style: { setProperty: (k, v) => (props[k] = v) } };
  });
  return {
    classes,
    cards,
    offsetWidth: 0,
    classList: {
      add: (...c) => c.forEach((x) => classes.add(x)),
      remove: (...c) => c.forEach((x) => classes.delete(x)),
    },
    querySelectorAll: (selector) =>
      selector === ".card" ? cards : selector === COUNTED ? figures : [],
  };
}

test("arriving on a page staggers the cards, capped", (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const view = fakeView(MAX_STAGGER + 3);
  playEntrance(view, true);
  assert.ok(view.classes.has("view-enter-page"));
  assert.deepEqual(
    view.cards.map((c) => c.props["--enter-i"]),
    ["0", "1", "2", "3", "4", "5", "5", "5"],
  );
  t.mock.timers.tick(ENTRANCE_MS);
  assert.deepEqual([...view.classes], ["view"]);
});

test("a reload of the same page dims, then fades without staggering", (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const view = fakeView(2);
  markRefreshing(view);
  assert.ok(view.classes.has("view-refreshing"));
  playEntrance(view, false);
  assert.deepEqual([...view.classes], ["view", "view-enter-swap"]);
  assert.equal(view.cards[0].props["--enter-i"], undefined);
});

test("a new entrance cancels the pending cleanup of the previous one", (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const view = fakeView(1);
  playEntrance(view, true);
  t.mock.timers.tick(ENTRANCE_MS - 10);
  playEntrance(view, false);
  t.mock.timers.tick(20);
  assert.ok(view.classes.has("view-enter-swap"));
  t.mock.timers.tick(ENTRANCE_MS);
  assert.deepEqual([...view.classes], ["view"]);
});

test("an entrance counts the key figures up to their value", (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  // Absente de Node : une version vide suffit, remplacée le temps du test.
  globalThis.requestAnimationFrame ??= () => {};
  const queue = [];
  let now = 0;
  t.mock.method(globalThis, "requestAnimationFrame", (f) => queue.push(f));
  t.mock.method(performance, "now", () => now);
  const text = { nodeType: 3, data: "57" };
  playEntrance(fakeView(1, [{ childNodes: [text] }]), true);
  assert.equal(text.data, "0");
  now = 1000;
  queue.splice(0).forEach((f) => f(now));
  assert.equal(text.data, "57");
});
