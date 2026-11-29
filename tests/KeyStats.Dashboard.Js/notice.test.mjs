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
    focused: false,
    focus() {
      this.focused = true;
      globalThis.document.activeElement = this;
    },
    contains(node) {
      return this.children.includes(node);
    },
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

test("closing a notice moves the focus to the given node", () => {
  const region = fakeNode("div");
  const title = fakeNode("h1");
  showNotice(region, "Phrase changée.", title);
  region.children[1].click();
  assert.deepEqual(region.children, []);
  assert.equal(title.focused, true);
});

test("a notice replacing a focused one focuses its own close button", () => {
  const region = fakeNode("div");
  showNotice(region, "Premier.");
  region.children[1].focus();
  showNotice(region, "Second.");
  assert.equal(globalThis.document.activeElement, region.children[1]);
});

test("a new notice replaces the previous one", () => {
  const region = fakeNode("div");
  showNotice(region, "Premier.");
  showNotice(region, "Second.");
  assert.equal(region.children.length, 2);
  assert.equal(region.children[0].textContent, "Second.");
});
