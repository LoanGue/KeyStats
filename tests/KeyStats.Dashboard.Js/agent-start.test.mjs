// Bouton Relancer de l'en-tête (agent-start.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import {
  FAILED_TITLE,
  showAgentStart,
  startLabel,
  waitAgentStopped,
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
  const button = {
    textContent: "Réessayer",
    title: FAILED_TITLE,
    hidden: false,
  };
  showAgentStart(button, false);
  assert.deepEqual(button, {
    textContent: "Relancer",
    title: "",
    hidden: true,
  });
  button.textContent = "Réessayer";
  showAgentStart(button, true);
  assert.equal(button.textContent, "Réessayer");
  assert.equal(button.hidden, false);
});

test("waiting for a stopped agent reads the status until it is down", async () => {
  const replies = [
    { agentRunning: true },
    new Error("no answer"),
    { agentRunning: false },
  ];
  let reads = 0;
  const read = async () => {
    const reply = replies[reads++];
    if (reply instanceof Error) throw reply;
    return reply;
  };
  assert.equal(await waitAgentStopped(read, { delayMs: 0 }), true);
  assert.equal(reads, 3);
});

test("waiting for a stopped agent gives up after the given reads", async () => {
  let reads = 0;
  const read = async () => {
    reads++;
    return { agentRunning: true };
  };
  assert.equal(await waitAgentStopped(read, { tries: 4, delayMs: 0 }), false);
  assert.equal(reads, 4);
});
