// Carte « Compteur à l'écran » de la page Réglages (settings-live.js).

import assert from "node:assert/strict";
import { afterEach, beforeEach, test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

const doc = installDocument();
const { liveCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/settings-live.js");

const realFetch = globalThis.fetch;
let focusListeners;
let stored;

beforeEach(() => {
  installDocument();
  focusListeners = [];
  globalThis.window = {
    addEventListener(type, l) {
      if (type === "focus") focusListeners.push(l);
    },
    removeEventListener(type, l) {
      focusListeners = focusListeners.filter((x) => x !== l);
    },
  };
  stored = { enabled: true, position: "bottomRight", opacity: 100 };
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ liveCounter: stored }),
  });
});

afterEach(() => {
  globalThis.fetch = realFetch;
  delete globalThis.window;
});

const focus = () => Promise.all(focusListeners.map((l) => l()));

/** Interrupteur de la carte : le seul nœud de rôle switch. */
function findSwitch(node) {
  if (node.attributes?.role === "switch") return node;
  for (const child of node.children ?? []) {
    const found = findSwitch(child);
    if (found) return found;
  }
  return null;
}

test("the switch follows a counter turned off from the tray while the window was away", async () => {
  const card = liveCard({ liveCounter: { ...stored } });
  doc.body.append(card);
  const sw = findSwitch(card);
  assert.equal(sw.attributes["aria-checked"], "true");

  stored = { ...stored, enabled: false };
  await focus();

  assert.equal(sw.attributes["aria-checked"], "false");
});

test("a card no longer on the page stops listening for focus", async () => {
  const card = liveCard({ liveCounter: { ...stored } });
  doc.body.append(card);
  doc.body.replaceChildren();

  await focus();

  assert.equal(focusListeners.length, 0);
});
