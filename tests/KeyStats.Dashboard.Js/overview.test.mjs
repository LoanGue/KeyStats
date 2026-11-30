// Précision sous le nombre de touches de la vue d'ensemble (keysNote, overview.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
const { keysNote } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/overview.js");

test("a kind filter says only keystrokes in sessions count", () => {
  assert.equal(
    keysNote({ kind: "prose" }),
    "appuis dans les sessions de cette nature",
  );
});

test("without a kind filter the note stays plain", () => {
  assert.equal(keysNote({}), "appuis");
  assert.equal(keysNote({ app: "3" }), "appuis");
  assert.equal(keysNote({ device: "2" }), "appuis");
});
