// Infobulles qui suivent l'axe : le formatter reçoit la liste des séries sous le pointeur.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

installDocument();
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "" });
globalThis.matchMedia = () => ({ matches: false });
const { binsOption } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/bins.js");
const { hoursCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/speed-breakdown.js");
const { distributionCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/speed-distribution.js");

const tip = (option, dataIndex) => option.tooltip.formatter([{ dataIndex }]);
const session = (localHour, realWpm) => ({
  startMs: 0,
  localHour,
  realWpm,
  durationMs: 60_000,
});

test("a histogram tooltip names the hovered bin and its count", () => {
  const option = binsOption(
    [
      { fromMs: 100, toMs: 200, count: 3 },
      { fromMs: 200, toMs: null, count: 1 },
    ],
    { count: (n) => `${n} fois`, axis: "délai" },
  );
  assert.equal(option.tooltip.trigger, "axis");
  assert.equal(tip(option, 0), "100 ms à 200 ms<br><b>3 fois</b>");
  assert.equal(tip(option, 1), "200 ms et plus<br><b>1 fois</b>");
});

test("the hourly speed tooltip answers on a typed hour and on an empty one", () => {
  const { option } = hoursCard([session(9, 60), session(9, 70)]);
  assert.equal(tip(option, 9), "<b>9 h à 10 h</b><br>65 mots/min · 2 sessions");
  assert.equal(tip(option, 3), "<b>3 h à 4 h</b><br>aucune session");
});

test("the speed distribution tooltip names the bin, and stays empty past the last", () => {
  const sessions = [session(9, 41), session(9, 44), session(9, 52)];
  const { option } = distributionCard(sessions);
  const bins = option.series[0].data.length - 1;
  assert.match(tip(option, 0), /^<b>40 à 45 mots\/min<\/b><br>2 sessions$/);
  assert.equal(tip(option, bins), "");
});
