// Carte « Bigrammes où gagner le plus » de la page Rythme, triable par gain possible, lenteur anormale ou taux de faute.

import { duration, nf, nf1, pct, shortDelay } from "./format.js";
import { el } from "./states.js";
import { key } from "./typos-text.js";

const MAX_ROWS = 15;

/** Temps à gagner : « 840 ms », « 12,4 s », puis « 3 min » à partir d'une minute. */
const gained = (v) => (v < 60000 ? shortDelay(v) : duration(v));

/** Lenteur signée à une décimale : « +1,8 », « −0,4 ». */
const signed = (v) => `${v < 0 ? "−" : "+"}${nf1.format(Math.abs(v))}`;

const label = (c) => (c === " " ? "␣" : c);

// column : index de la colonne triée, assombrie dans l'en-tête. La route range déjà les bigrammes par gain décroissant.
const sorts = [
  {
    label: "Gain possible",
    column: 3,
    rows: (all) => all.filter((b) => b.gainMs > 0),
  },
  {
    label: "Lenteur anormale",
    column: 4,
    rows: (all) =>
      all.filter((b) => b.slowness > 0).sort((x, y) => y.slowness - x.slowness),
  },
  {
    label: "Taux de faute",
    column: 5,
    rows: (all) =>
      all
        .filter((b) => b.errorRate > 0)
        .sort((x, y) => y.errorRate - x.errorRate || y.count - x.count),
  },
];

/** Barre décorative, de largeur value / max. */
function bar(className, value, max) {
  const fill = el("span", className);
  fill.setAttribute("aria-hidden", "true");
  fill.style.width = max > 0 ? `${(Math.max(value, 0) / max) * 100}%` : "0";
  return fill;
}

function row(b, maxGain, maxRate) {
  // Le flex vit dans un span : posé sur la cellule, il lui ôterait son rôle de cellule.
  const pair = el("span", "rhythm-pair");
  pair.append(
    key(b.a, false),
    key(b.b, false),
    el("span", "rhythm-pair-text", label(b.a) + label(b.b)),
  );
  const delay = el("span", "rhythm-delay");
  delay.append(
    el("span", null, shortDelay(b.medianMs)),
    el("span", "rhythm-fast", `rapide ${shortDelay(b.fastMs)}`),
  );
  const gain = el("span", "rhythm-gain");
  gain.append(
    bar("rhythm-gain-bar", b.gainMs, maxGain),
    el("span", null, b.gainMs > 0 ? gained(b.gainMs) : "—"),
  );
  const track = el("span", "rhythm-rate-track");
  track.setAttribute("aria-hidden", "true");
  track.append(bar("rhythm-rate-bar", b.errorRate, maxRate));
  const rate = el("span", "rhythm-rate");
  rate.append(track, el("span", null, pct(b.errorRate)));
  const tr = el("tr");
  for (const cell of [
    pair,
    nf.format(b.count),
    delay,
    gain,
    signed(b.slowness),
    rate,
  ]) {
    const td = el("td");
    td.append(cell);
    tr.append(td);
  }
  return tr;
}

function emptyRow(columns) {
  const td = el(
    "td",
    "rhythm-none",
    "Aucun bigramme de ce genre sur cette période.",
  );
  td.colSpan = columns;
  const tr = el("tr");
  tr.append(td);
  return tr;
}

export function bigramsCard(bigrams) {
  const card = {
    title: "Bigrammes où gagner le plus",
    note: "Gain possible = fréquence × écart entre le délai médian du bigramme et son délai rapide, celui atteint une fois sur quatre, à la précision de mesure près : le temps gagné si chaque passage était tapé comme les meilleurs. Un enchaînement toujours régulier, même lent, n'offre donc rien. La lenteur anormale ignore la fréquence : elle mesure, en écarts types, combien le bigramme est plus lent que l'ensemble de vos enchaînements.",
    wide: true,
  };
  if (!bigrams.length)
    return {
      ...card,
      empty:
        "Aucun enchaînement mesuré au moins dix fois sans pause sur cette période : le gain possible ne se mesure pas encore.",
    };
  const group = el("div", "seg small");
  group.setAttribute("role", "group");
  group.setAttribute("aria-label", "Trier par");
  const aside = el("div", "rhythm-sort");
  aside.append(el("span", "rhythm-sort-label", "Trier par"), group);
  const heads = [
    "Bigramme",
    "Fréquence",
    "Délai médian",
    "Gain possible",
    "Lenteur",
    "Taux de faute",
  ].map((h) => el("th", null, h));
  const headRow = el("tr");
  headRow.append(...heads);
  const thead = el("thead");
  thead.append(headRow);
  const body = el("tbody");
  const table = el("table", "rhythm-bigrams");
  table.setAttribute("aria-label", "Bigrammes");
  table.append(thead, body);
  const scroll = el("div", "rhythm-scroll");
  scroll.append(table);
  const maxGain = Math.max(...bigrams.map((b) => b.gainMs));
  const maxRate = Math.max(...bigrams.map((b) => b.errorRate));
  // Les boutons restent en place : le focus ne se perd pas au changement de tri.
  const buttons = sorts.map((s) => {
    const node = el("button", null, s.label);
    node.type = "button";
    node.addEventListener("click", () => show(s));
    return node;
  });
  group.append(...buttons);
  const show = (sort) => {
    sorts.forEach((s, i) =>
      buttons[i].setAttribute("aria-pressed", String(s === sort)),
    );
    heads.forEach((th, i) => {
      th.classList.toggle("sorted", i === sort.column);
      if (i === sort.column) th.setAttribute("aria-sort", "descending");
      else th.removeAttribute("aria-sort");
    });
    const rows = sort.rows([...bigrams]).slice(0, MAX_ROWS);
    body.replaceChildren(...rows.map((b) => row(b, maxGain, maxRate)));
    if (!rows.length) body.append(emptyRow(heads.length));
  };
  show(sorts[0]);
  return { ...card, aside, body: scroll };
}
