// Ligne d'état de la carte Export CSV (settings-export.js) après la réponse de /api/export.

import assert from "node:assert/strict";
import { test } from "node:test";

import { describe } from "../../src/KeyStats.Dashboard/wwwroot/js/settings-export.js";

test("a failure that left the key-by-key file names it with its folder", () => {
  const [text, bad] = describe({
    outcome: "failed",
    folder: String.raw`C:\Users\a\Documents`,
    files: ["keystats-frappes-2026-11-01_2026-11-27.csv"],
  });
  assert.equal(bad, true);
  assert.match(text, /keystats-frappes-2026-11-01_2026-11-27\.csv/);
  assert.match(text, /de C:\\Users\\a\\Documents\./);
  assert.match(text, /n'a pas pu être supprimé/);
  assert.match(text, /supprimez-le vous-même/);
});

test("a failure without a left file keeps the generic text", () => {
  const [text, bad] = describe({ outcome: "failed", folder: null, files: [] });
  assert.equal(bad, true);
  assert.match(text, /^L'export a échoué\. Vérifiez que le dossier/);
});

test("a completed export lists the files written", () => {
  const [text, bad] = describe({
    outcome: "done",
    folder: String.raw`D:\Export`,
    files: ["a.csv", "b.csv"],
    unreadable: 0,
  });
  assert.equal(bad, undefined);
  assert.equal(
    text,
    String.raw`2 fichiers écrits dans D:\Export : a.csv, b.csv.`,
  );
});
