// État de chargement différé des vues (states.js).

import assert from "node:assert/strict";
import { mock, test } from "node:test";

import {
  LOADING_DELAY_MS,
  showLoadingLater,
} from "../../src/KeyStats.Dashboard/wwwroot/js/states.js";

mock.timers.enable({ apis: ["setTimeout"] });

/** Vue factice : seul son premier enfant compte pour savoir si la page l'a remplie. */
const fakeView = () => ({ firstChild: { old: true } });

test("a view that answers before the delay never shows the loading state", () => {
  const view = fakeView();
  const shown = [];
  const cancel = showLoadingLater(view, () => true, (v) => shown.push(v));
  mock.timers.tick(LOADING_DELAY_MS - 1);
  cancel();
  mock.timers.tick(LOADING_DELAY_MS);
  assert.deepEqual(shown, []);
});

test("a slow view shows the loading state after the delay", () => {
  const view = fakeView();
  const shown = [];
  showLoadingLater(view, () => true, (v) => shown.push(v));
  mock.timers.tick(LOADING_DELAY_MS);
  assert.deepEqual(shown, [view]);
});

test("the loading state never covers content the page already wrote", () => {
  const view = fakeView();
  const shown = [];
  showLoadingLater(view, () => true, (v) => shown.push(v));
  view.firstChild = { fresh: true };
  mock.timers.tick(LOADING_DELAY_MS);
  assert.deepEqual(shown, []);
});

test("a render replaced by a newer one leaves the loading state to the newer one", () => {
  const shown = [];
  showLoadingLater(fakeView(), () => false, (v) => shown.push(v));
  mock.timers.tick(LOADING_DELAY_MS);
  assert.deepEqual(shown, []);
});
