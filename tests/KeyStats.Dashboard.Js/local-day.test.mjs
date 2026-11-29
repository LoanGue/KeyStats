// Heure murale d'une minute du jour local, changements d'heure compris (local-day.js).

import assert from "node:assert/strict";
import { test } from "node:test";

// Fuseau fixé avant tout calcul de date : Node relit TZ à chaque affectation.
process.env.TZ = "Europe/Paris";
const { dayLength, wallClock } = await import(
  "../../src/KeyStats.Dashboard/wwwroot/js/local-day.js"
);

test("dayLength counts the minutes of a local day", () => {
  assert.equal(dayLength("2026-11-23"), 1440);
  assert.equal(dayLength("2026-03-29"), 1380);
  assert.equal(dayLength("2026-10-25"), 1500);
});

test("wallClock reads elapsed minutes as wall-clock time", () => {
  assert.deepEqual(wallClock("2026-11-23", 0), { hour: 0, minute: 0 });
  assert.deepEqual(wallClock("2026-11-23", 615), { hour: 10, minute: 15 });
});

test("wallClock skips the lost hour of the spring change", () => {
  assert.deepEqual(wallClock("2026-03-29", 119), { hour: 1, minute: 59 });
  assert.deepEqual(wallClock("2026-03-29", 120), { hour: 3, minute: 0 });
  assert.deepEqual(wallClock("2026-03-29", 1379), { hour: 23, minute: 59 });
});

test("wallClock repeats the hour of the autumn change", () => {
  assert.deepEqual(wallClock("2026-10-25", 150), { hour: 2, minute: 30 });
  assert.deepEqual(wallClock("2026-10-25", 210), { hour: 2, minute: 30 });
  assert.deepEqual(wallClock("2026-10-25", 1499), { hour: 23, minute: 59 });
});

const { hourRows, minuteSeries, sixHours } = await import(
  "../../src/KeyStats.Dashboard/wwwroot/js/keyboard-detail.js"
);

test("minuteSeries spans the local day, no trailing run on a short day", () => {
  const short = minuteSeries("2026-03-29", [{ minute: 5, presses: 2 }]);
  assert.equal(short.length, 1380);
  const long = minuteSeries("2026-10-25", [{ minute: 1499, presses: 4 }]);
  assert.equal(long.length, 1500);
  assert.deepEqual(long[1499], [1499, 4]);
});

test("hourRows names each hour by its wall-clock time", () => {
  const minutes = [
    { minute: 130, presses: 3 },
    { minute: 190, presses: 2 },
    { minute: 1439, presses: 1 },
  ];
  assert.deepEqual(
    hourRows("2026-10-25", minutes).map(([h]) => h),
    [
      "2 h – 3 h",
      "2 h – 3 h (heure répétée)",
      "22 h – 23 h",
    ],
  );
  assert.deepEqual(
    hourRows("2026-03-29", [{ minute: 130, presses: 1 }]).map(([h]) => h),
    ["3 h – 4 h"],
  );
});

test("sixHours places the axis labels on wall-clock hours", () => {
  assert.deepEqual(sixHours("2026-11-23", 1440), [0, 360, 720, 1080, 1440]);
  assert.deepEqual(sixHours("2026-03-29", 1380), [0, 300, 660, 1020, 1380]);
  assert.deepEqual(sixHours("2026-10-25", 1500), [0, 420, 780, 1140, 1500]);
});
