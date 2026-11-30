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

test("a reread answered after a save leaves the saved state on display", async () => {
  // Le GET part au focus, l'interrupteur est cliqué et enregistré, puis la réponse périmée arrive.
  let answer;
  globalThis.fetch = async (path, init) => {
    if (init?.method === "POST") {
      stored = { ...stored, ...JSON.parse(init.body).liveCounter };
      const reply = { outcome: "saved", agentApplied: true };
      return {
        ok: true,
        json: async () => ({ ...reply, settings: { liveCounter: stored } }),
      };
    }
    const before = { liveCounter: { ...stored } };
    await new Promise((resolve) => (answer = resolve));
    return { ok: true, json: async () => before };
  };
  const card = liveCard({ liveCounter: { ...stored } });
  doc.body.append(card);
  const sw = findSwitch(card);

  const reread = focus();
  await sw.dispatch("click");
  assert.equal(sw.attributes["aria-checked"], "false");
  answer();
  await reread;

  assert.equal(sw.attributes["aria-checked"], "false");
});

test("a card no longer on the page stops listening for focus", async () => {
  const card = liveCard({ liveCounter: { ...stored } });
  doc.body.append(card);
  assert.equal(focusListeners.length, 1);
  doc.body.replaceChildren();

  await focus();

  assert.equal(focusListeners.length, 0);
});
