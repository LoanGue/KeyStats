// Graphiques gardés d'un rendu à l'autre (charts.js) : reprise sous la même clé, puis libération.

import assert from "node:assert/strict";
import { test } from "node:test";

globalThis.ResizeObserver = class {
  observe() {}
  disconnect() {
    this.disconnected = true;
  }
};

const { drawKept, releaseDetached } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/charts.js");

/** Zone de graphique réduite à ce que charts.js lit : attributs, présence dans la page, remplacement. */
function fakeNode(label) {
  const attrs = new Map([
    ["class", "chart"],
    ["aria-label", label],
  ]);
  const node = {
    isConnected: true,
    getAttribute: (k) => attrs.get(k) ?? null,
    setAttribute: (k, v) => attrs.set(k, v),
    removeAttribute: (k) => attrs.delete(k),
    replaceWith(other) {
      node.isConnected = false;
      other.isConnected = true;
    },
  };
  return node;
}

/** echarts réduit : chaque instance note ses options et sa libération. */
function fakeEcharts() {
  const charts = [];
  return {
    charts,
    init(node) {
      const chart = {
        node,
        options: [],
        disposed: false,
        setOption: (option, opts) => chart.options.push([option, opts]),
        resize: () => {},
        dispose: () => (chart.disposed = true),
      };
      charts.push(chart);
      return chart;
    },
  };
}

test("a re-render of the same card morphs the kept chart", () => {
  const echarts = fakeEcharts();
  const first = fakeNode("avant");
  assert.equal(drawKept(echarts, "#/vitesse A 0", first, { v: 1 }), first);

  first.isConnected = false; // nouveau rendu : l'ancienne carte quitte la page
  const second = fakeNode("après");
  const used = drawKept(echarts, "#/vitesse A 0", second, { v: 2 });

  assert.equal(used, first);
  assert.equal(first.isConnected, true);
  assert.equal(first.getAttribute("aria-label"), "après");
  assert.equal(echarts.charts.length, 1);
  assert.deepEqual(echarts.charts[0].options.at(-1), [
    { v: 2 },
    { notMerge: true },
  ]);
  releaseDetached();
  assert.equal(echarts.charts[0].disposed, false);
});

test("a chart no render takes back is released, another key starts fresh", () => {
  const echarts = fakeEcharts();
  const old = fakeNode("vitesse");
  drawKept(echarts, "#/vitesse B 0", old, {});
  old.isConnected = false;

  const other = fakeNode("rythme");
  assert.equal(drawKept(echarts, "#/rythme B 0", other, {}), other);
  assert.equal(echarts.charts.length, 2);

  releaseDetached();
  assert.equal(echarts.charts[0].disposed, true);
  assert.equal(echarts.charts[1].disposed, false);
  // Libéré : un rendu suivant sous l'ancienne clé ne le reprend plus.
  const again = fakeNode("vitesse");
  assert.equal(drawKept(echarts, "#/vitesse B 0", again, {}), again);
  assert.equal(echarts.charts.length, 3);
});
