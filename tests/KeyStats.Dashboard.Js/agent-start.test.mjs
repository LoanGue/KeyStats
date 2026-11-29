// Bouton Relancer de l'en-tête (agent-start.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import {
  FAILED_TITLE,
  showAgentStart,
  startLabel,
} from "../../src/KeyStats.Dashboard/wwwroot/js/agent-start.js";

const ok = { text: "Relancer", title: "" };
const again = { text: "Réessayer", title: FAILED_TITLE };

test("an agent running after the request resets the button", () => {
  assert.deepEqual(startLabel({ outcome: "started", agentRunning: true }), ok);
  assert.deepEqual(startLabel({ outcome: "running", agentRunning: true }), ok);
});

test("a failed start or a failed request offers to try again", () => {
  assert.deepEqual(
    startLabel({ outcome: "failed", agentRunning: false }),
    again,
  );
  assert.deepEqual(startLabel(null), again);
});

test("a hidden button gets its label back for the next stop", () => {
  const button = { textContent: "Réessayer", title: FAILED_TITLE, hidden: false };
  showAgentStart(button, false);
  assert.deepEqual(button, { textContent: "Relancer", title: "", hidden: true });
  button.textContent = "Réessayer";
  showAgentStart(button, true);
  assert.equal(button.textContent, "Réessayer");
  assert.equal(button.hidden, false);
});
