// Matrice des combinaisons (shortcuts-combos.js) sur le document factice : rôles de grille,
// tabulation itinérante et ligne de détail.

import assert from "node:assert/strict";
import { test } from "node:test";

import { installDocument } from "./fake-dom.mjs";

const doc = installDocument();
const { combosCard } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/shortcuts-combos.js");

const groups = ["Lettres", "Chiffres"];
const combos = [
  {
    modifier: "Ctrl",
    cells: [{ count: 3, lastDay: "2026-11-20" }, { count: 0 }],
  },
  {
    modifier: "Alt",
    cells: [{ count: 0 }, { count: 1, lastDay: "2026-11-21" }],
  },
];

/** Carte montée, avec un focus qui déclenche blur puis focus comme un navigateur. */
function mount() {
  installDocument();
  const { body } = combosCard(groups, combos, []);
  doc.body.append(body);
  const [table] = body.all("table");
  const cells = body
    .all("td")
    .filter((td) => td.attributes.role === "gridcell");
  const detail = body.children.find((n) => n.className === "shortcuts-detail");
  for (const td of cells)
    td.focus = () => {
      const previous = doc.activeElement;
      doc.activeElement = td;
      previous?.dispatch?.("blur");
      td.dispatch("focus");
    };
  return { table, cells, detail };
}

const tabStops = (cells) => cells.filter((td) => td.tabIndex === 0);

test("the matrix is a grid whose data cells are grid cells", () => {
  const { table, cells } = mount();
  assert.equal(table.attributes.role, "grid");
  assert.equal(table.attributes["aria-label"], "Combinaisons de touches");
  assert.equal(cells.length, 4);
});

test("exactly one cell is in the tab order, the first one", () => {
  const { cells } = mount();
  assert.deepEqual(tabStops(cells), [cells[0]]);
  assert.ok(cells.slice(1).every((td) => td.tabIndex === -1));
});

test("the tab stop follows the focus moved by the arrow keys", async () => {
  const { cells } = mount();
  cells[0].focus();
  await cells[0].dispatch("keydown", { key: "ArrowDown" });
  assert.equal(doc.activeElement, cells[2]);
  assert.deepEqual(tabStops(cells), [cells[2]]);
  await cells[2].dispatch("keydown", { key: "End" });
  assert.equal(doc.activeElement, cells[3]);
  assert.deepEqual(tabStops(cells), [cells[3]]);
});

test("the detail line follows focus and hover, then falls back", async () => {
  const { cells, detail } = mount();
  const hint = detail.textContent;
  cells[0].focus();
  assert.match(
    detail.textContent,
    /^Ctrl \+ Lettres : 3 fois, dernier usage le /,
  );
  await cells[3].dispatch("mouseenter");
  assert.match(detail.textContent, /^Alt \+ Chiffres : 1 fois/);
  await cells[3].dispatch("mouseleave");
  assert.match(detail.textContent, /^Ctrl \+ Lettres : 3 fois/);
  doc.body.focus();
  await cells[0].dispatch("blur");
  assert.equal(detail.textContent, hint);
  await cells[1].dispatch("mouseenter");
  assert.equal(detail.textContent, "Ctrl + Chiffres : jamais");
  await cells[1].dispatch("mouseleave");
  assert.equal(detail.textContent, hint);
});
