// Courbe de progression de la vue d'ensemble (vitesse, précision ou temps), jour par jour ou semaine par semaine.

import { chartFailed, describedBy, fillTable } from "./chart-card.js";
import { baseOption, loadCharts, mount, token, valueAxis } from "./charts.js";
import { dayTick, duration, isoDayLong, isoWeek, nf1 } from "./format.js";
import { DHAKAL_2018, readingKey, sd } from "./reading-key.js";
import { el } from "./states.js";

const { wpm } = DHAKAL_2018;

// Mesures de la courbe : valeur d'un jour ou d'une semaine (null = aucune session), unité et légende.
const measures = {
  vitesse: {
    label: "Vitesse réelle",
    unit: "mots/min",
    legend: "Vitesse réelle en mots par minute, corrections déduites",
    of: (w) => (w.realWpm == null ? null : Math.round(w.realWpm * 10) / 10),
    raw: (w) => w.realWpm,
    format: (v) => `${nf1.format(v)}\u00a0mots/min`,
    spread: (s) => `±\u00a0${nf1.format(s)}\u00a0mots/min`,
    reference: `${nf1.format(wpm.mean)}\u00a0±\u00a0${nf1.format(wpm.sd)}\u00a0mots/min`,
  },
  precision: {
    label: "Précision",
    unit: "% de frappes justes",
    legend: "Part des frappes qui ne sont pas effacées ensuite",
    of: (w) => (w.accuracy == null ? null : Math.round(w.accuracy * 1000) / 10),
    raw: (w) => (w.accuracy == null ? null : w.accuracy * 100),
    format: (v) => `${nf1.format(v)}\u202f%`,
    // Pas de repère publié : l'étude de référence ne compte que les fautes laissées, pas les frappes effacées.
    spread: (s) => `±\u00a0${nf1.format(s)}\u00a0pt`,
  },
  temps: {
    label: "Temps d'écriture",
    unit: "min",
    legend: "Temps passé à écrire, pauses exclues",
    of: (w) => Math.round(w.writingMs / 60000),
    // Minutes écrites comme ailleurs : « 42 min », « 1 h 30 min » ; zéro reste « 0 min » sur l'axe.
    format: (v) => (v === 0 ? `0\u00a0min` : duration(v * 60000)),
    ownTicks: true,
  },
};
let measure = "vitesse";

/**
 * Pas de la courbe : points de la route, graduation, titre de l'infobulle et mots du titre et des notes.
 * Le jour se lit à midi local, pour que la graduation tombe sur la bonne date.
 */
export const grains = {
  jour: {
    label: "Par jour",
    title: "Progression jour par jour",
    column: "Jour",
    points: (data) => data.days,
    tick: (d) => dayTick.format(new Date(`${d.day}T12:00:00`)),
    head: (d) => isoDayLong(d.day),
    unit: "jours",
    between: "d'un jour à l'autre",
    current: "aujourd'hui n'est pas fini, donc partiel",
  },
  semaine: {
    label: "Par semaine",
    title: "Progression semaine par semaine",
    column: "Semaine",
    points: (data) => data.weeks,
    tick: (w) => `S${isoWeek(w.monday)}`,
    head: (w) => `Semaine ${isoWeek(w.monday)}`,
    unit: "semaines",
    between: "d'une semaine à l'autre",
    current: "la dernière semaine est en cours, donc partielle",
  },
};
let grain = "jour";

/** Au-delà, les points ne sont plus marqués : la courbe seule reste lisible (une année de jours). */
const markedPoints = 62;

export function chartOption(points, id, g) {
  const m = measures[id];
  const color = token("--chart");
  const values = points.map((p) => m.of(p));
  const last = points.length - 1;
  const partial = points[last].partial;
  // Le jour ou la semaine en cours est tracé en pointillé depuis le précédent.
  const done = values.map((v, i) => (partial && i === last ? null : v));
  const current = values.map((v, i) => {
    if (!partial || i < last - 1) return null;
    // Seul le point en cours est marqué, en creux.
    return i === last ? { value: v, symbol: "circle", symbolSize: 10 } : v;
  });
  const line = { color, width: 2.5 };
  const base = baseOption();
  return {
    ...base,
    xAxis: {
      type: "category",
      data: points.map(g.tick),
      boundaryGap: false,
      axisLine: { lineStyle: { color: token("--border-strong") } },
      axisTick: { show: false },
      axisLabel: { color: token("--muted"), fontSize: 12 },
    },
    yAxis: valueAxis({
      name: m.unit,
      scale: id !== "temps",
      ...(m.ownTicks && { minInterval: 1, axisLabel: { formatter: m.format } }),
    }),
    tooltip: {
      ...base.tooltip,
      trigger: "axis",
      formatter: (items) => {
        const i = items[0].dataIndex;
        const v = values[i];
        const head = `${g.head(points[i])}${points[i].partial ? " (en cours)" : ""}`;
        return `<b>${head}</b><br>${v == null ? "aucune session" : m.format(v)}`;
      },
    },
    series: [
      {
        type: "line",
        data: done,
        lineStyle: line,
        itemStyle: { color, borderColor: token("--surface"), borderWidth: 2 },
        symbol: "circle",
        symbolSize: 9,
        showSymbol: points.length <= markedPoints,
      },
      {
        type: "line",
        data: current,
        lineStyle: { ...line, type: [6, 6] },
        itemStyle: {
          color: token("--surface"),
          borderColor: color,
          borderWidth: 2.5,
        },
        symbol: "none",
        tooltip: { show: false },
      },
    ],
  };
}

/**
 * Clé de lecture sous la courbe : sens, écart type des points tracés et repère publié s'il y en a un.
 * Le point en cours, partiel, est laissé de côté ; chaque point pèse son temps d'écriture, comme dans les moyennes,
 * et compte avant l'arrondi de la courbe.
 * null pour le temps d'écriture, qui n'a pas de sens meilleur.
 */
export function progressKey(points, id, g) {
  const m = measures[id];
  if (!m.spread) return null;
  const kept = points.filter((p) => !p.partial && m.raw(p) != null);
  const spread = sd(
    kept.map((p) => m.raw(p)),
    kept.map((p) => p.writingMs),
  );
  return {
    sense: "up",
    spread: spread == null ? null : `${m.spread(spread)} ${g.between}`,
    reference: m.reference,
  };
}

/** Valeurs de la courbe pour le tableau masqué des lecteurs d'écran. */
const tableRows = (points, m, g) =>
  points.map((p) => {
    const v = m.of(p);
    return [
      `${g.head(p)}${p.partial ? " (en cours)" : ""}`,
      v == null ? "aucune session" : m.format(v),
    ];
  });

/** Boutons à bascule, un par entrée de choices ; onPick(id) au clic, press(id) marque le choix. */
function toggles(label, choices, onPick) {
  const group = el("div", "measure");
  group.setAttribute("role", "group");
  group.setAttribute("aria-label", label);
  for (const [id, c] of Object.entries(choices)) {
    const b = el("button", "measure-btn", c.label);
    b.type = "button";
    b.dataset.choice = id;
    b.addEventListener("click", () => onPick(id));
    group.append(b);
  }
  const press = (current) => {
    for (const b of group.children)
      b.setAttribute("aria-pressed", String(b.dataset.choice === current));
  };
  return { group, press };
}

/**
 * Section de la courbe, sur data.days et data.weeks de /api/overview, jour par jour par défaut ;
 * attach() la trace une fois la section dans la page.
 */
export function renderProgress(data) {
  const section = el("section", "card progress");
  const head = el("div", "progress-head");
  const title = el("div");
  const heading = el("h2");
  const legend = el("p");
  title.append(heading, legend);
  const grainPick = toggles("Pas de la courbe", grains, (id) => {
    grain = id;
    draw();
  });
  const measurePick = toggles("Mesure affichée", measures, (id) => {
    measure = id;
    draw();
  });
  const controls = el("div", "progress-controls");
  controls.append(grainPick.group, measurePick.group);
  const chartNode = el("div", "progress-chart");
  const { hidden, table } = describedBy(chartNode);
  head.append(title, controls);
  let key = el("p", "reading-key");
  section.append(head, chartNode, key, hidden);

  const option = () =>
    chartOption(grains[grain].points(data), measure, grains[grain]);
  let chart = null;
  function draw() {
    const m = measures[measure];
    const g = grains[grain];
    const points = g.points(data);
    heading.textContent = g.title;
    legend.textContent = points[points.length - 1].partial
      ? `${m.legend} · ${g.current}`
      : m.legend;
    chartNode.setAttribute(
      "aria-label",
      `Courbe de progression sur ${points.length} ${g.unit} : ${m.label.toLowerCase()}`,
    );
    grainPick.press(grain);
    measurePick.press(measure);
    fillTable(table, [g.column, m.label], tableRows(points, m, g));
    const spec = progressKey(points, measure, g);
    const next = spec ? readingKey(spec) : el("p", "reading-key");
    next.hidden = !spec;
    key.replaceWith(next);
    key = next;
    if (chart) chart.setOption(option(), true);
  }
  draw();
  // Le graphique se trace une fois la section dans la page, pour qu'il en connaisse la taille.
  return {
    section,
    attach: async () => {
      try {
        const echarts = await loadCharts();
        if (chartNode.isConnected) chart = mount(echarts, chartNode, option());
      } catch {
        // Sans ECharts, seule la courbe manque : les chiffres et le tableau restent.
        // Page quittée pendant le chargement : la courbe n'est plus affichée, rien à remplacer.
        if (chartNode.isConnected)
          chartFailed(
            chartNode,
            "La courbe n'a pas pu être affichée : le fichier vendor/echarts/echarts.min.js est introuvable.",
          );
      }
    },
  };
}
