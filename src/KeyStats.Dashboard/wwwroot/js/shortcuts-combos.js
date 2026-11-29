// Carte « Touches enfoncées ensemble » de la page Raccourcis : touches tenues par appui et matrice
// des combinaisons de chaque modificateur avec chaque groupe de touches.

import { dayLong, nf, pct } from "./format.js";
import { el } from "./states.js";

const LEVELS = 5;

const presses = (n) => `${nf.format(n)} appui${n > 1 ? "s" : ""}`;

/** Teinte de 1 (rare) à LEVELS (fréquent), en échelle logarithmique ; 0 si jamais. */
function level(count, max) {
  if (!count) return 0;
  if (max <= 1) return LEVELS;
  return 1 + Math.round(((LEVELS - 1) * Math.log(count)) / Math.log(max));
}

const lastUse = (iso) => dayLong.format(new Date(`${iso}T12:00:00`));

function cellText(modifier, group, c) {
  if (!c.count) return `${modifier} + ${group} : jamais`;
  const times = `${nf.format(c.count)} fois`;
  return `${modifier} + ${group} : ${times}, dernier usage le ${lastUse(c.lastDay)}`;
}

/** Nom affiché d'une ligne : Ctrl + Alt réunit aussi AltGr, que Windows envoie ainsi. */
const rowName = (m) => (m === "Ctrl + Alt" ? "Ctrl + Alt, AltGr" : m);

/** Case visée par une touche de navigation depuis [row, col], ou null pour une autre touche. */
export function moveCell([row, col], key, rows, cols) {
  const to = {
    ArrowLeft: [row, col - 1],
    ArrowRight: [row, col + 1],
    ArrowUp: [row - 1, col],
    ArrowDown: [row + 1, col],
    Home: [row, 0],
    End: [row, cols - 1],
  }[key];
  if (!to) return null;
  return [
    Math.min(rows - 1, Math.max(0, to[0])),
    Math.min(cols - 1, Math.max(0, to[1])),
  ];
}

const detailHint =
  "Survol d'une case, ou Tab puis les flèches : nombre de fois et dernier usage.";

/**
 * Une seule case de la matrice est dans l'ordre de tabulation ; les flèches, Début et Fin
 * déplacent le focus. La ligne de détail suit la case survolée ou focalisée.
 */
function navigable(cells, detail) {
  let at = cells[0][0];
  const hint = () => (detail.textContent = detailHint);
  cells.forEach((row, r) =>
    row.forEach((td, c) => {
      td.tabIndex = td === at ? 0 : -1;
      td.addEventListener("focus", () => {
        // Clic ou flèche : la case focalisée devient celle que Tab retrouvera.
        at.tabIndex = -1;
        at = td;
        td.tabIndex = 0;
        detail.textContent = td.dataset.detail;
      });
      td.addEventListener("blur", hint);
      td.addEventListener(
        "mouseenter",
        () => (detail.textContent = td.dataset.detail),
      );
      td.addEventListener("mouseleave", () => {
        // Revenir à la case focalisée s'il y en a une, sinon à l'aide.
        const focused = cells.flat().includes(document.activeElement);
        detail.textContent = focused
          ? document.activeElement.dataset.detail
          : detailHint;
      });
      td.addEventListener("keydown", (event) => {
        const next = moveCell([r, c], event.key, cells.length, row.length);
        if (!next) return;
        event.preventDefault();
        cells[next[0]][next[1]].focus();
      });
    }),
  );
}

function matrix(groups, combos, detail) {
  const max = Math.max(
    1,
    ...combos.flatMap((r) => r.cells.map((c) => c.count)),
  );
  const head = el("tr");
  const corner = el("td");
  corner.setAttribute("aria-hidden", "true");
  head.append(corner, ...groups.map((g) => el("th", null, g)));
  const thead = el("thead");
  thead.append(head);
  const body = el("tbody");
  const cells = [];
  for (const row of combos) {
    const tr = el("tr");
    const th = el("th", null, rowName(row.modifier));
    th.scope = "row";
    tr.append(th);
    cells.push([]);
    row.cells.forEach((c, i) => {
      const text = cellText(rowName(row.modifier), groups[i], c);
      const td = el("td");
      // Implicite dans une table role="grid" ; explicite pour les tests et les lecteurs anciens.
      td.setAttribute("role", "gridcell");
      td.dataset.detail = text;
      const tile = el("span", `shortcuts-tile l${level(c.count, max)}`);
      tile.title = text;
      td.append(tile, el("span", "sr-only", text));
      tr.append(td);
      cells.at(-1).push(td);
    });
    body.append(tr);
  }
  // Grille : les lecteurs d'écran passent en mode focus, et les flèches arrivent à moveCell.
  const table = el("table", "shortcuts-matrix");
  table.setAttribute("role", "grid");
  table.setAttribute("aria-label", "Combinaisons de touches");
  table.append(thead, body);
  if (cells.length && cells[0].length) navigable(cells, detail);
  // Zone défilante sur fenêtre étroite : le focus d'une case la fait défiler.
  const scroll = el("div", "shortcuts-scroll");
  scroll.append(table);
  return scroll;
}

function heatLegend() {
  const box = el("div", "shortcuts-heat-legend");
  const ramp = el("span", "shortcuts-ramp");
  ramp.setAttribute("aria-hidden", "true");
  for (let i = 1; i <= LEVELS; i++) ramp.append(el("span", `l${i}`));
  box.append(el("span", null, "rare"), ramp, el("span", null, "fréquent"));
  return box;
}

/** Part des appuis faits avec 1, 2, 3, puis 4 touches ou plus tenues. */
function chordShares(chords) {
  const sum = chords.reduce((s, c) => s + c.presses, 0);
  const buckets = [1, 2, 3, 4].map((keys) =>
    chords
      .filter((c) => (keys < 4 ? c.keys === keys : c.keys >= 4))
      .reduce((s, c) => s + c.presses, 0),
  );
  const box = el("div", "shortcuts-chords");
  box.append(el("h3", null, "Touches tenues à chaque appui"));
  const list = el("dl");
  buckets.forEach((n, i) => {
    const label =
      i === 3 ? "4 touches ou plus" : `${i + 1} touche${i ? "s" : ""}`;
    const item = el("div");
    item.append(
      el("dt", null, label),
      el("dd", null, sum ? pct(n / sum) : "—"),
      el("dd", "shortcuts-chord-count", presses(n)),
    );
    list.append(item);
  });
  box.append(list);
  return box;
}

export function combosCard(groups, combos, chords) {
  const body = el("div", "shortcuts-combos");
  // Déjà lue par les lecteurs d'écran dans la case focalisée.
  const detail = el("p", "shortcuts-detail", detailHint);
  detail.setAttribute("aria-hidden", "true");
  body.append(
    matrix(groups, combos, detail),
    detail,
    el(
      "p",
      "shortcuts-help",
      "Une case grise : combinaison jamais observée sur la période.",
    ),
  );
  if (chords.length) body.append(chordShares(chords));
  return {
    title: "Touches enfoncées ensemble",
    note: "Pour chaque touche tenue (ligne), avec quel groupe de touches elle a été combinée (colonne).",
    wide: true,
    aside: heatLegend(),
    body,
  };
}
