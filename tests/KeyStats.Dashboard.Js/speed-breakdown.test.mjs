// Heure de la journée d'une session sur la page Vitesse (speed-breakdown.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { sessionHour } from "../../src/KeyStats.Dashboard/wwwroot/js/speed-breakdown.js";

test("the local hour from /api/speed wins over the browser hour", () => {
  // 00:00 UTC : 19 h la veille à UTC−5, quel que soit le fuseau du navigateur.
  assert.equal(sessionHour({ startMs: Date.UTC(2026, 10, 25), localHour: 19 }), 19);
  assert.equal(sessionHour({ startMs: Date.UTC(2026, 10, 25), localHour: 0 }), 0);
});

test("a session written before the offset was kept falls back to the browser hour", () => {
  const startMs = Date.UTC(2026, 10, 25, 13, 30);
  const browser = new Date(startMs).getHours();
  assert.equal(sessionHour({ startMs, localHour: null }), browser);
  assert.equal(sessionHour({ startMs }), browser);
});
