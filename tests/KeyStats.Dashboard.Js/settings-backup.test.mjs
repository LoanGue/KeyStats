// Carte « Sauvegarde » des Réglages (settings-backup.js) : message après le choix d'un dossier, ligne du dernier échec.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { failureText, folderText } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/settings-backup.js");

test("unreadable data is not blamed on the chosen folder", () => {
  const [text, bad] = folderText({ outcome: "unchecked" });
  assert.equal(bad, true);
  assert.match(text, /n'ont pas pu être lues/);
  assert.doesNotMatch(text, /keystats\.db/);
});

test("a foreign database is still named as such", () => {
  const [text, bad] = folderText({ outcome: "foreign" });
  assert.equal(bad, true);
  assert.match(text, /n'est pas une sauvegarde de ces données/);
});

test("the last failure shows its date and cause, never a message", () => {
  const text = failureText({
    failedMs: Date.UTC(2026, 10, 30, 2),
    failureCode: "access",
  });
  assert.match(text, /^Dernier échec : .*2026.*\(accès refusé au dossier\)$/);
  assert.match(failureText({ failedMs: 0, failureCode: "zzz" }), /\(erreur inattendue\)$/);
  assert.equal(failureText({ failedMs: null }), null);
  assert.match(
    failureText({ failedMs: 0, failureCode: "foreign" }),
    /autre fichier keystats\.db, laissé intact/,
  );
});
