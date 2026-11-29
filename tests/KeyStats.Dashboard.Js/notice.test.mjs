// Avis sous l'en-tête (notice.js).

import assert from "node:assert/strict";
import { test } from "node:test";

/** Nœud factice : ce que showNotice et el() en utilisent. */
function fakeNode(tag) {
  const listeners = {};
  return {
    tag,
    children: [],
    textContent: "",
    replaceChildren(...nodes) {
      this.children = nodes;
    },
    addEventListener(type, listener) {
      listeners[type] = listener;
    },
    click() {
      listeners.click?.();
    },
  };
}

globalThis.document = { createElement: fakeNode };
const { showNotice } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/notice.js");

test("a notice shows its text with a close button that empties the region", () => {
  const region = fakeNode("div");
  showNotice(region, "Phrase changée.");
  const [text, close] = region.children;
  assert.equal(text.textContent, "Phrase changée.");
  assert.equal(close.textContent, "Fermer");
  assert.equal(close.type, "button");
  close.click();
  assert.deepEqual(region.children, []);
});

test("a new notice replaces the previous one", () => {
  const region = fakeNode("div");
  showNotice(region, "Premier.");
  showNotice(region, "Second.");
  assert.equal(region.children.length, 2);
  assert.equal(region.children[0].textContent, "Second.");
});
