// Carte Chiffrement de la page Réglages (settings-key.js) : où va la réponse d'une demande quand la
// carte ou son formulaire a quitté la page pendant l'attente.

import assert from "node:assert/strict";
import { afterEach, test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

const doc = installDocument();
const { helloMessage, keyCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/settings-key.js");

const key = (hello) => ({
  setup: true,
  unlocked: true,
  hello,
  passphrase: true,
});

const realFetch = globalThis.fetch;
afterEach(() => {
  globalThis.fetch = realFetch;
});

/** fetch factice dont la réponse attend reply(body). */
function pendingFetch() {
  let reply;
  const answer = new Promise((resolve) => {
    reply = resolve;
  });
  globalThis.fetch = async () => ({ ok: true, json: () => answer });
  return reply;
}

/** Carte posée dans le document, avec un ctx factice qui retient les avis et les relectures de la clé. */
function mount(hello) {
  installDocument();
  const ctx = {
    key: key(hello),
    notices: [],
    refreshes: 0,
    notify(text) {
      this.notices.push(text);
    },
    refreshKey() {
      this.refreshes++;
      return Promise.resolve();
    },
    unlock() {},
    retry() {},
  };
  const section = keyCard(ctx);
  doc.body.append(section);
  // La ligne d'état de la carte, hors du formulaire.
  const status = section.children.find((n) => n.attributes.role === "status");
  return { ctx, section, status };
}

/** Ouvre le formulaire, le remplit et l'envoie ; rend l'attente de sa réponse. */
async function sendPhrase(section) {
  await section.find("Changer la phrase…").dispatch("click");
  const [current, next, again] = section
    .all("input")
    .filter((input) => input.type === "password");
  current.value = "ancienne phrase de test";
  next.value = again.value = "nouvelle phrase de test";
  return section.all("form")[0].dispatch("submit");
}

test("a phrase changed after the card left the page goes to the notice", async () => {
  const { ctx, section, status } = mount(false);
  const reply = pendingFetch();
  const sent = sendPhrase(section);
  doc.body.replaceChildren();
  reply({ outcome: "done", key: key(false) });
  await sent;
  assert.equal(ctx.notices.length, 1);
  assert.match(ctx.notices[0], /^Phrase changée\./);
  assert.equal(status.hidden, true);
});

test("a phrase changed while the form was redrawn goes to the card's status line", async () => {
  const { ctx, section, status } = mount(false);
  const reply = pendingFetch();
  const sent = sendPhrase(section);
  // Hello activé ailleurs entre-temps : la carte change de forme et redessine le formulaire.
  reply({ outcome: "done", key: key(true) });
  await sent;
  assert.deepEqual(ctx.notices, []);
  assert.match(status.textContent, /^Phrase changée\./);
  assert.equal(status.hidden, false);
  assert.equal(doc.activeElement, status);
});

test("Windows Hello activated after the card left the page goes to the notice", async () => {
  const { ctx, section } = mount(false);
  const reply = pendingFetch();
  const sent = section.find("Réactiver Windows Hello").dispatch("click");
  doc.body.replaceChildren();
  reply({ outcome: "done", key: key(true) });
  await sent;
  assert.deepEqual(ctx.notices, ["Windows Hello est activé."]);
  assert.equal(ctx.refreshes, 1);
});

test("a refused Windows Hello after the card left the page only rereads the key", async () => {
  const { ctx, section } = mount(false);
  const reply = pendingFetch();
  const sent = section.find("Réactiver Windows Hello").dispatch("click");
  doc.body.replaceChildren();
  reply({ outcome: "refused", key: key(false) });
  await sent;
  assert.deepEqual(ctx.notices, []);
  assert.equal(ctx.refreshes, 1);
});

test("Windows Hello activated on a card still shown stays in the card", async () => {
  const { ctx, section, status } = mount(false);
  const reply = pendingFetch();
  const sent = section.find("Réactiver Windows Hello").dispatch("click");
  reply({ outcome: "done", key: key(true) });
  await sent;
  assert.deepEqual(ctx.notices, []);
  assert.equal(status.textContent, "Windows Hello est activé.");
  assert.equal(doc.activeElement, status);
});

test("Hello missing on the machine gets its own message, other failures the refusal", () => {
  const [unavailable, bad] = helloMessage("unavailable");
  assert.equal(bad, true);
  assert.match(unavailable, /^Windows Hello n'est pas configuré sur ce PC\./);
  assert.match(
    helloMessage("refused")[0],
    /^Windows Hello n'a pas pu être activé\./,
  );
  assert.match(
    helloMessage("hello")[0],
    /^Windows Hello n'a pas pu être activé\./,
  );
  assert.deepEqual(helloMessage("done"), ["Windows Hello est activé.", false]);
});
