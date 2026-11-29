// Étape « Windows Hello » de l'assistant (setup-hello.js) : message d'échec selon la réponse.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

const doc = installDocument();
const { helloStep } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/setup-hello.js");

/** Étape montée ; rend son alerte et ses boutons. */
function mount() {
  doc.body.replaceChildren();
  const step = helloStep(
    () => {},
    () => {},
  );
  doc.body.append(...step.body);
  const alert = step.body.find((n) => n.attributes.role === "alert");
  return { step, alert };
}

const text = (node) =>
  node.children.map((c) => c.textContent + text(c)).join("") ||
  node.textContent;

test("Hello not set up on the machine says what to configure", () => {
  const { step, alert } = mount();
  step.unavailable();
  assert.equal(alert.hidden, false);
  const words = text(alert);
  assert.match(words, /Windows Hello n'est pas configuré sur ce PC\./);
  assert.match(words, /Options de connexion/);
  assert.equal(doc.activeElement.textContent, "Réessayer");
});

test("a refused prompt keeps the refusal text", () => {
  const { step, alert } = mount();
  step.failed();
  const words = text(alert);
  assert.match(words, /Windows Hello n'a pas pu être activé\./);
  assert.doesNotMatch(words, /n'est pas configuré/);
});
