// Carte de graphique commune aux pages : titre, légende, zone ECharts et tableau masqué de ses valeurs.

import { drawKept, loadCharts, releaseDetached } from "./charts.js";
import { el } from "./states.js";

export const chartsMissing =
  "Le graphique n'a pas pu être affiché : le fichier vendor/echarts/echarts.min.js est introuvable.";

/** Note d'une carte bâtie sur les tables par jour, qui ignorent l'application, la nature et le clavier choisis. */
export const unfilteredKeys =
  "Le filtre d'application, de nature ou de clavier ne s'applique pas à cette carte.";

let serial = 0;

/** Donne à node le rôle voulu (img par défaut), décrit par un tableau masqué à placer à côté de lui. */
export function describedBy(node, role = "img") {
  node.setAttribute("role", role);
  // Masqué dans un bloc : un tableau ne se réduit pas sous la largeur de son contenu.
  const hidden = el("div", "sr-only");
  const table = el("table");
  table.id = `chart-values-${++serial}`;
  hidden.append(table);
  node.setAttribute("aria-describedby", table.id);
  return { hidden, table };
}

/** Remplit table : une ligne d'en-têtes, puis une ligne par liste de cellules. */
export function fillTable(table, headers, rows) {
  const line = (tag, cells) => {
    const tr = el("tr");
    tr.append(...cells.map((c) => el(tag, null, c)));
    return tr;
  };
  table.replaceChildren(
    line("th", headers),
    ...rows.map((cells) => line("td", cells)),
  );
}

/** Remplace un graphique qui n'a pas pu être tracé par un message lisible. */
export function chartFailed(node, text = chartsMissing) {
  node.classList.add("chart-missing");
  node.removeAttribute("role");
  node.removeAttribute("aria-label");
  node.textContent = text;
}

/** Pastille de couleur décorative ; forme : dot, line, square ou rien. */
export function swatch(color, shape) {
  const node = el("span", shape ? `swatch ${shape}` : "swatch");
  node.setAttribute("aria-hidden", "true");
  node.style.background = `var(${color})`;
  return node;
}

/** Lignes « libellé … valeur » d'une carte de chiffres, séparées par un filet : [libellé, valeur]. */
export function cardLines(items) {
  const box = el("div", "card-lines");
  for (const [label, value] of items) {
    const row = el("div", "card-line");
    row.append(el("span", null, label), el("span", "card-line-value", value));
    box.append(row);
  }
  return box;
}

/** Légende : [libellé, forme (dot, line, square), jeton CSS de la couleur]. */
export function legend(items) {
  const box = el("div", "chart-legend");
  for (const [label, shape, color] of items) {
    const item = el("span");
    item.append(swatch(color, shape), label);
    box.append(item);
  }
  return box;
}

/**
 * Carte d'un graphique. spec : title, note (texte ou nœuds), aside (nœud en haut à droite), wide,
 * className, footnote, et soit empty (message à la place du graphique), soit body (contenu HTML
 * déjà lisible), label, headers, rows (tableau masqué) et option, l'un ou l'autre ou les deux ;
 * after : contenu lisible placé sous le graphique.
 */
export function chartCard(spec) {
  const section = el(
    "section",
    ["card chart-card", spec.wide && "wide", spec.className]
      .filter(Boolean)
      .join(" "),
  );
  const head = el("div", "chart-head");
  const text = el("div");
  const note = el("p");
  note.append(...[spec.note ?? []].flat());
  text.append(el("h2", null, spec.title), note);
  head.append(text);
  if (spec.aside) head.append(spec.aside);
  section.append(head);
  let node = null;
  if (spec.empty) section.append(el("p", "chart chart-missing", spec.empty));
  else if (spec.body) section.append(spec.body);
  if (!spec.empty && spec.option) {
    node = el("div", "chart");
    const { hidden, table } = describedBy(node);
    node.setAttribute("aria-label", spec.label);
    fillTable(table, spec.headers, spec.rows);
    section.append(node, hidden);
  }
  if (spec.after) section.append(spec.after);
  if (spec.footnote) section.append(el("p", "chart-footnote", spec.footnote));
  return {
    section,
    node,
    option: node ? spec.option : null,
    key: spec.key ?? spec.title,
  };
}

/**
 * Trace les cartes une fois dans la page ; sans ECharts, seules leurs zones de graphique changent.
 * Une carte de même page, même titre et même rang parmi les cartes de ce titre reprend le graphique
 * du rendu précédent (drawKept) : c.node devient ce nœud. Les graphiques sortis de la page et non
 * repris sont ensuite libérés, y compris hors d'un rendu de page (détail du Clavier).
 */
export async function drawCharts(cards, isCurrent) {
  const drawn = cards.filter((c) => c.node);
  // Aucune carte de la page ne porte de graphique : ECharts n'a pas à être chargé.
  if (drawn.length === 0) return;
  const shown = () => drawn.filter((c) => c.node.isConnected);
  let echarts;
  try {
    echarts = await loadCharts();
  } catch {
    if (isCurrent()) for (const c of shown()) chartFailed(c.node);
    return;
  }
  if (!isCurrent()) return;
  // Clé : page (sans les filtres), titre, puis rang parmi les cartes du même titre.
  const page = location.hash.split("?")[0];
  const seen = new Map();
  for (const c of shown()) {
    const n = seen.get(c.key) ?? 0;
    seen.set(c.key, n + 1);
    c.node = drawKept(echarts, `${page} ${c.key} ${n}`, c.node, c.option);
  }
  releaseDetached();
}
