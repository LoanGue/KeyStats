// Confirmation de l'assistant après POST /api/setup (setup-done.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { confirmation } from "../../src/KeyStats.Dashboard/wwwroot/js/setup-done.js";

const key = (hello) => ({
  setup: true,
  unlocked: true,
  hello,
  passphrase: true,
});

test("done shows what was asked and whether the agent restarted", () => {
  const result = { outcome: "done", agentRestarted: true };
  assert.deepEqual(confirmation(result, { hello: true, lost: false }), {
    hello: true,
    restarted: true,
  });
});

test("already without a lost answer closes the wizard", () => {
  const result = { outcome: "already", agentRestarted: false };
  assert.equal(
    confirmation(result, { hello: true, lost: false, key: key(true) }),
    null,
  );
});

test("already after a lost answer confirms from the key read again", () => {
  const result = { outcome: "already", agentRestarted: false };
  assert.deepEqual(
    confirmation(result, { hello: true, lost: true, key: key(false) }),
    {
      hello: false,
      restarted: null,
    },
  );
});

test("already after a lost answer without a readable key closes the wizard", () => {
  const result = { outcome: "already", agentRestarted: false };
  assert.equal(
    confirmation(result, { hello: true, lost: true, key: null }),
    null,
  );
  assert.equal(
    confirmation(result, { hello: true, lost: true, key: { setup: false } }),
    null,
  );
});
