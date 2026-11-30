// Loading of ECharts by the shared chart cards (js/chart-card.js).

import assert from "node:assert/strict";
import { test } from "node:test";

import { drawCharts } from "../../src/KeyStats.Dashboard/wwwroot/js/chart-card.js";

test("a page whose cards have no chart does not load ECharts", async () => {
  let asked = false;
  globalThis.window = {
    get echarts() {
      asked = true;
      return undefined;
    },
  };
  try {
    await drawCharts([{ node: null }, { node: null }], () => true);
  } finally {
    delete globalThis.window;
  }
  assert.equal(asked, false);
});

test("a card with a chart still loads ECharts and mounts its option", async () => {
  const set = [];
  globalThis.window = {
    echarts: { init: () => ({ setOption: (o) => set.push(o) }) },
  };
  globalThis.ResizeObserver = class {
    observe() {}
  };
  globalThis.location = { hash: "#/vitesse" };
  const option = { series: [] };
  try {
    await drawCharts(
      [{ node: { isConnected: true }, option }, { node: null }],
      () => true,
    );
  } finally {
    delete globalThis.window;
    delete globalThis.ResizeObserver;
    delete globalThis.location;
  }
  assert.deepEqual(set, [option]);
});
