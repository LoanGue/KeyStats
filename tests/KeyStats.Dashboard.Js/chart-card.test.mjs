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

/** Zone de graphique : attributs, présence dans la page, remplacement par un autre nœud. */
function fakeNode() {
  const attrs = new Map();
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

/** Trace des cartes [titre] sur la page hash ; renvoie les cartes, dont c.node est le nœud tracé. */
async function draw(hash, titles, disposed) {
  globalThis.window = {
    echarts: {
      init: (node) => ({
        node,
        setOption() {},
        resize() {},
        dispose: () => disposed.push(node),
      }),
    },
  };
  globalThis.ResizeObserver = class {
    observe() {}
    disconnect() {}
  };
  globalThis.location = { hash };
  const cards = titles.map((key) => ({ key, node: fakeNode(), option: {} }));
  try {
    await drawCharts(cards, () => true);
  } finally {
    delete globalThis.window;
    delete globalThis.ResizeObserver;
    delete globalThis.location;
  }
  return cards;
}

const leave = (cards) => cards.forEach((c) => (c.node.isConnected = false));

test("a filter change takes back each chart, by page, title and rank", async () => {
  const disposed = [];
  const first = await draw("#/vitesse?period=week", ["A", "B", "B"], disposed);
  leave(first);
  const second = await draw(
    "#/vitesse?period=month",
    ["B", "A", "B"],
    disposed,
  );
  // Même titre, même rang : la carte reprend le nœud, que letters.js lie ensuite.
  assert.equal(second[0].node, first[1].node);
  assert.equal(second[1].node, first[0].node);
  assert.equal(second[2].node, first[2].node);
  assert.deepEqual(disposed, []);

  leave(second);
  const other = await draw("#/rythme", ["A"], disposed);
  assert.notEqual(other[0].node, first[0].node);
  // Les graphiques de Vitesse, sortis de la page et non repris, sont libérés.
  assert.equal(disposed.length, 3);
});

test("a chart drawn outside a page render frees the one it replaces", async () => {
  const disposed = [];
  const [detail] = await draw("#/clavier", ["Touche A"], disposed);
  detail.node.isConnected = false;
  const [next] = await draw("#/clavier", ["Touche B"], disposed);
  assert.notEqual(next.node, detail.node);
  assert.deepEqual(disposed, [detail.node]);
});
