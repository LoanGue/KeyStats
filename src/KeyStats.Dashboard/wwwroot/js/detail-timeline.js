// Frise interactive de la page Détail (maquette Détail) : zoom, position de la fenêtre, touche choisie
// et ses mesures, tableau pour les lecteurs d'écran. Le dessin vit dans detail-frieze.js.

import { describedBy, fillTable } from "./chart-card.js";
import {
  drawFrieze,
  end,
  friezeSvg,
  keyFull,
  keyLabel,
  offset,
} from "./detail-frieze.js";
import { nf, shortDelay } from "./format.js";
import { el } from "./states.js";

/** Fenêtres proposées par le zoom, en millisecondes. */
const spans = [
  250, 500, 1000, 2000, 5000, 10e3, 30e3, 60e3, 120e3, 300e3, 600e3, 1800e3,
];
const firstSpan = 1000;
/** Crans du curseur de position par largeur de fenêtre. */
const notches = 20;
const columns = [
  "Touche",
  "Enfoncée à",
  "Durée d'appui",
  "Depuis la touche précédente",
  "Chevauchement",
  "Effacée ensuite",
];
const legendItems = [
  ["Appui, de l'enfoncement au relâchement", "press"],
  ["Touche effacée ensuite", "erased"],
  ["Retour arrière", "backspace"],
  ["Chevauchement", "overlap"],
];

function zoomButton(label, text) {
  const button = el("button", "detail-zoom", text);
  button.type = "button";
  if (label) button.setAttribute("aria-label", label);
  return button;
}

function legend() {
  const box = el("div", "detail-legend");
  for (const [label, cls] of legendItems) {
    const item = el("span");
    const mark = el("span", `detail-swatch ${cls}`);
    mark.setAttribute("aria-hidden", "true");
    item.append(mark, label);
    box.append(item);
  }
  return box;
}

/** Mesures de l'appui choisi ; la frise, en curseur, les annonce elle-même. */
function factsRow(presses) {
  const box = el("div", "detail-facts");
  box.setAttribute("aria-hidden", "true");
  const kbd = el("kbd", "detail-kbd");
  const values = columns.slice(1, 5).map((label) => {
    const cell = el("div");
    const value = el("div", "detail-fact-value");
    cell.append(el("div", "detail-fact-label", label), value);
    box.append(cell);
    return value;
  });
  box.prepend(kbd);
  const show = (i) => {
    const p = presses[i];
    kbd.textContent = keyLabel(p.key);
    row(presses, i)
      .slice(1, 5)
      .forEach((text, k) => (values[k].textContent = text));
  };
  return { box, show };
}

/** Lignes au plus dans le tableau masqué : au-delà, un lecteur d'écran lirait des milliers de lignes. */
const tableCap = 200;
const hintText =
  "Flèches : touche précédente ou suivante. Page précédente, Page suivante : une fenêtre plus tôt ou plus tard. Début, Fin : première ou dernière touche. Valeurs de la fenêtre dans le tableau qui suit.";
let hintSerial = 0;

/**
 * Appui visé par une touche depuis l'appui sel, ou null pour une autre touche. Haut et bas
 * doublent droite et gauche, comme pour tout curseur ; les pages sautent une fenêtre de span ms.
 */
export function keyTarget(presses, sel, key, span) {
  if (!presses.length) return null;
  const last = presses.length - 1;
  const at = presses[sel].downMs;
  switch (key) {
    case "ArrowRight":
    case "ArrowUp":
      return Math.min(last, sel + 1);
    case "ArrowLeft":
    case "ArrowDown":
      return Math.max(0, sel - 1);
    case "Home":
      return 0;
    case "End":
      return last;
    case "PageUp": {
      const i = presses.findIndex((p) => p.downMs >= at + span);
      return i < 0 ? last : i;
    }
    case "PageDown":
      return Math.max(
        0,
        presses.findLastIndex((p) => p.downMs <= at - span),
      );
    default:
      return null;
  }
}

/** Indices gardés dans le tableau masqué, plafond appliqué et nombre d'appuis laissés de côté. */
export function tableRows(shown, cap = tableCap) {
  return {
    rows: shown.slice(0, cap),
    cap,
    left: Math.max(0, shown.length - cap),
  };
}

/** Enveloppe fn(from, span, …) pour ne l'appeler que si la fenêtre a changé depuis l'appel d'avant. */
export function onWindowChange(fn) {
  let last = null;
  return (from, span, ...rest) => {
    const key = `${from}/${span}`;
    if (key === last) return;
    last = key;
    fn(from, span, ...rest);
  };
}

/** Ligne du tableau pour l'appui i, dans l'ordre de columns. */
function row(presses, i) {
  const p = presses[i];
  return [
    keyFull(p.key),
    offset(p.downMs),
    p.holdMs == null ? "inconnue" : shortDelay(p.holdMs),
    i ? shortDelay(p.downMs - presses[i - 1].downMs) : "première touche",
    p.overlapMs ? shortDelay(p.overlapMs) : "aucun",
    p.erased ? "oui" : "non",
  ];
}

/**
 * Frise d'une session : presses de /api/detail/keys, au moins un appui. Renvoie aside (zoom), note
 * (fenêtre affichée) et body ; title est donné par l'appelant. La frise est un curseur : la valeur
 * est l'appui choisi, que les flèches déplacent.
 */
export function timeline(presses, durationMs, sessionText) {
  const total = Math.max(1, durationMs, ...presses.slice(-50).map(end));
  let span = Math.min(total, firstSpan);
  let from = 0;
  let sel = 0;

  const note = el("span");
  const zoomOut = zoomButton("Dézoomer", "−");
  const zoomIn = zoomButton("Zoomer", "+");
  const whole = zoomButton(null, "Toute la session");
  const aside = el("div", "detail-zoom-group");
  aside.setAttribute("role", "group");
  aside.setAttribute("aria-label", "Zoom");
  aside.append(zoomOut, zoomIn, whole);

  const chart = friezeSvg();
  const { hidden, table } = describedBy(chart, "slider");
  // Nom court et fixe : la fenêtre affichée est dite par la note et le curseur de position.
  chart.setAttribute("aria-label", "Frise des appuis de la session");
  const hint = el("p", null, hintText);
  hint.id = `detail-hint-${++hintSerial}`;
  hidden.prepend(hint);
  chart.setAttribute("aria-describedby", `${hint.id} ${table.id}`);
  chart.setAttribute("aria-valuemin", "1");
  chart.setAttribute("aria-valuemax", String(presses.length));
  const position = el("input", "detail-position");
  position.type = "range";
  position.min = "0";
  position.setAttribute("aria-label", "Position de la fenêtre dans la session");
  const facts = factsRow(presses);
  const body = el("div", "detail-body");
  body.append(chart, hidden, position, legend(), facts.box);

  const clamp = (f) => Math.max(0, Math.min(f, total - span));
  /** Un appui est visible quand il tient entier dans la fenêtre. */
  const visible = (p) => p.downMs >= from && end(p) <= from + span;
  /** Pas du curseur de position : la fenêtre en notches crans, le dernier cran touche la fin. */
  const notch = () => span / notches;

  /** Rempli seulement quand la fenêtre change : choisir un appui ne la change pas. */
  const fill = onWindowChange((_from, _span, shown) => {
    const { rows, cap, left } = tableRows(shown);
    fillTable(
      table,
      columns,
      rows.map((i) => row(presses, i)),
    );
    if (left)
      table.prepend(
        el(
          "caption",
          null,
          `Les ${nf.format(cap)} premiers appuis de la fenêtre ; zoomer ou déplacer la fenêtre pour les ${nf.format(left)} autres.`,
        ),
      );
  });

  function draw() {
    const to = from + span;
    const range = `${offset(from)} – ${offset(to)}`;
    const shown = drawFrieze(chart, presses, { from, span, sel });
    const p = presses[sel];
    chart.setAttribute("aria-valuenow", String(sel + 1));
    chart.setAttribute(
      "aria-valuetext",
      `${keyFull(p.key)}, enfoncée à ${offset(p.downMs)}, durée d'appui ${row(presses, sel)[2]}`,
    );
    fill(from, span, shown);
    note.textContent = `${sessionText} · fenêtre affichée : ${range}`;
    position.hidden = span >= total;
    position.max = String(Math.ceil((total - span) / notch()));
    position.value = String(Math.round(from / notch()));
    position.setAttribute("aria-valuetext", range);
    zoomIn.disabled = span <= spans[0];
    zoomOut.disabled = whole.disabled = span >= total;
    facts.show(sel);
  }

  /** Choisit l'appui i et déplace la fenêtre s'il en sort. */
  function select(i) {
    sel = Math.max(0, Math.min(i, presses.length - 1));
    const p = presses[sel];
    if (!visible(p)) from = clamp(p.downMs - span / 5);
    draw();
  }

  /** Nouvelle largeur de fenêtre, centrée sur l'appui choisi s'il est visible. */
  function zoom(next) {
    const p = presses[sel];
    const center = visible(p) ? p.downMs : from + span / 2;
    span = Math.min(total, next);
    from = clamp(center - span / 2);
    draw();
  }

  zoomIn.addEventListener("click", () =>
    zoom(spans.findLast((s) => s < span) ?? spans[0]),
  );
  zoomOut.addEventListener("click", () =>
    zoom(spans.find((s) => s > span) ?? total),
  );
  whole.addEventListener("click", () => zoom(total));
  position.addEventListener("input", () => {
    from = clamp(Number(position.value) * notch());
    draw();
  });
  chart.addEventListener("click", (event) => {
    const hit = event.target.closest("[data-index]");
    if (hit) select(Number(hit.dataset.index));
  });
  chart.addEventListener("keydown", (event) => {
    const next = keyTarget(presses, sel, event.key, span);
    if (next == null) return;
    event.preventDefault();
    select(next);
  });

  draw();
  return { aside, note, body };
}
