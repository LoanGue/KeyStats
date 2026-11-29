// État de la clé dans l'en-tête (key-state.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { keyHeader } from "../../src/KeyStats.Dashboard/wwwroot/js/key-state.js";

const shownOf = (h) =>
  Object.entries(h)
    .filter(([name, value]) => name !== "note" && value)
    .map(([name]) => name);

test("an unreadable key is unknown, neither locked nor unlocked", () => {
  const h = keyHeader(null);
  assert.deepEqual(shownOf(h), []);
  assert.equal(h.note.text, "État du chiffrement inconnu");
});

test("encryption not set up offers the setup wizard", () => {
  const h = keyHeader({ setup: false, unlocked: false, hello: false, passphrase: false });
  assert.deepEqual(shownOf(h), ["setup"]);
  assert.equal(h.note.text, "Chiffrement non configuré");
  assert.match(h.note.title, /seules les statistiques sont enregistrées/);
});

test("locked data with an unlock method shows the unlock button and no note", () => {
  const h = keyHeader({ setup: true, unlocked: false, hello: true, passphrase: false });
  assert.deepEqual(shownOf(h), ["locked", "unlock"]);
  assert.equal(h.note, null);
});

test("locked data with no unlock method says so", () => {
  const h = keyHeader({ setup: true, unlocked: false, hello: false, passphrase: false });
  assert.deepEqual(shownOf(h), ["locked"]);
  assert.equal(h.note.text, "Aucun déverrouillage disponible");
});

test("unlocked data shows the lock button", () => {
  const h = keyHeader({ setup: true, unlocked: true, hello: true, passphrase: true });
  assert.deepEqual(shownOf(h), ["open", "lock"]);
  assert.equal(h.note, null);
});
