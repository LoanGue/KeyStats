// Enregistrement d'une carte de la page Réglages (saveSettings, settings-card.js).

import assert from "node:assert/strict";
import { afterEach, test } from "node:test";

import { saveSettings } from "../../src/KeyStats.Dashboard/wwwroot/js/settings-card.js";

const realFetch = globalThis.fetch;
afterEach(() => {
  globalThis.fetch = realFetch;
});

const messages = {
  restarted: "relancé",
  applied: "pris",
  pending: "en attente",
  stopped: "arrêté",
};

/** Ligne d'état factice : garde le dernier message et s'il est en erreur. */
function fakeStatus() {
  return {
    node: { closest: () => null },
    shown: null,
    show(text, bad) {
      this.shown = { text, bad: Boolean(bad) };
    },
  };
}

/** Réponse de POST /api/settings, servie par un fetch factice. */
async function save(reply) {
  globalThis.fetch = async () => ({ ok: true, json: async () => reply });
  const status = fakeStatus();
  const result = await saveSettings({ activeGapMs: 1000 }, status, messages);
  return { result, shown: status.shown };
}

const saved = (fields) => ({
  outcome: "saved",
  agentApplied: false,
  restarted: false,
  agentStopped: false,
  settings: {},
  ...fields,
});

test("an agent stopped for the thresholds shows the stopped message as an error", async () => {
  const { result, shown } = await save(saved({ agentStopped: true }));
  assert.deepEqual(shown, { text: "arrêté", bad: true });
  assert.equal(result.agentStopped, true);
});

test("a restarted agent shows the restarted message", async () => {
  const { shown } = await save(saved({ agentApplied: true, restarted: true }));
  assert.deepEqual(shown, { text: "relancé", bad: false });
});

test("a reloaded or absent agent shows applied or pending", async () => {
  assert.deepEqual((await save(saved({ agentApplied: true }))).shown, {
    text: "pris",
    bad: false,
  });
  assert.deepEqual((await save(saved({}))).shown, {
    text: "en attente",
    bad: false,
  });
});

test("restarted and stopped fall back to applied and pending", async () => {
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => saved({ agentStopped: true }),
  });
  const status = fakeStatus();
  const only = { applied: "pris", pending: "en attente" };
  await saveSettings({}, status, only);
  assert.deepEqual(status.shown, { text: "en attente", bad: true });
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => saved({ agentApplied: true, restarted: true }),
  });
  await saveSettings({}, status, only);
  assert.deepEqual(status.shown, { text: "pris", bad: false });
});

test("a failed request shows the write failure and returns null", async () => {
  globalThis.fetch = async () => {
    throw new Error("hors ligne");
  };
  const status = fakeStatus();
  assert.equal(await saveSettings({}, status, messages), null);
  assert.equal(status.shown.bad, true);
});
