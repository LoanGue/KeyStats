// Détail d'une touche de la page Clavier : mesures de la période et appuis selon l'heure de la journée
// (/api/keyboard/minutes).

import { baseOption, token, valueAxis } from "./charts.js";
import { nf, pct, shortDelay } from "./format.js";
import { gap, measures } from "./keyboard-measures.js";
import { el } from "./states.js";

const appuis = measures.appuis.text;
const dayMinutes = 1440;
const hour = (h) => `${h} h`;
const clock = (minute) =>
  `${hour(Math.floor(minute / 60) % 24)} ${String(minute % 60).padStart(2, "0")}`;

function tile(label, value, caption) {
  const box = el("div", "key-tile");
  box.append(
    el("span", "key-tile-label", label),
    el("span", "key-tile-value", value ?? "—"),
    el("span", "key-tile-caption", caption),
  );
  return box;
}

/** Les quatre mesures de la touche ; « — » sans mesure. */
function tiles(info, data) {
  const v = (id) => measures[id].value(info, data);
  const lenteur = v("lenteur");
  const box = el("div", "key-tiles");
  box.append(
    tile("% du total", pct(v("part")), "des appuis"),
    tile(
      "Taux de faute",
      info.errorRate == null ? null : pct(info.errorRate),
      "de la prose tapée",
    ),
    tile(
      "Durée d'appui",
      info.holdMs == null ? null : shortDelay(info.holdMs),
      "médiane",
    ),
    tile(
      "Lenteur",
      lenteur == null ? null : gap(lenteur),
      "délai avant elle, face à la moyenne",
    ),
  );
  return box;
}

/**
 * Écart type du lissage, en minutes : assez large pour fondre les minutes isolées en une tendance,
 * assez étroit pour garder visible une pause d'une heure.
 */
const sigma = 20;
/** Pas de la courbe, en minutes. */
const step = 5;
const kernel = Array.from(
  { length: 3 * sigma + 1 },
  (_, d) =>
    Math.exp(-(d * d) / (2 * sigma * sigma)) / (sigma * Math.sqrt(2 * Math.PI)),
);

/**
 * Densité des appuis sur la journée, de 0 h à 24 h par pas de 5 minutes : noyau gaussien circulaire
 * (23 h 50 voisine de 0 h 10), en appuis à l'heure, moyenne des jours où la touche a servi.
 */
export function density(minutes, days) {
  const perMinute = new Float64Array(dayMinutes);
  for (const m of minutes) perMinute[m.minute] += m.presses;
  const points = [];
  for (let t = 0; t <= dayMinutes; t += step) {
    let sum = 0;
    for (let d = -3 * sigma; d <= 3 * sigma; d++)
      sum += perMinute[(t + d + dayMinutes) % dayMinutes] * kernel[Math.abs(d)];
    points.push([t, (sum * 60) / days]);
  }
  return points;
}

/** Appuis à l'heure de l'infobulle, à l'unité ; sous un demi-appui, la courbe n'est pas nulle pour autant. */
export function rate(v) {
  if (v < 0.5) return "moins d'un appui à l'heure";
  const n = Math.round(v);
  return `environ ${nf.format(n)} appui${n > 1 ? "s" : ""} à l'heure`;
}

function densityOption(points) {
  const base = baseOption();
  const color = token("--chart");
  return {
    ...base,
    grid: { ...base.grid, top: 28 },
    xAxis: {
      type: "value",
      min: 0,
      max: dayMinutes,
      axisLine: { lineStyle: { color: token("--border-strong") } },
      axisTick: { show: false },
      splitLine: { show: false },
      axisLabel: {
        color: token("--muted"),
        fontSize: 12,
        customValues: [0, 360, 720, 1080, 1440],
        formatter: (m) => hour(m / 60),
      },
    },
    yAxis: valueAxis({ name: "appuis à l'heure", min: 0 }),
    tooltip: {
      ...base.tooltip,
      formatter: (items) =>
        `<b>${clock(items[0].value[0])}</b><br>${rate(items[0].value[1])}`,
    },
    series: [
      {
        type: "line",
        data: points,
        smooth: true,
        showSymbol: false,
        lineStyle: { color, width: 2 },
        itemStyle: { color },
        areaStyle: { color, opacity: 0.12 },
      },
    ],
  };
}

/** Appuis de la période heure par heure, pour le tableau masqué du graphique. */
export function hourRows(minutes) {
  const hours = new Map();
  for (const m of minutes) {
    const h = Math.floor(m.minute / 60);
    hours.set(h, (hours.get(h) ?? 0) + m.presses);
  }
  return [...hours].map(([h, n]) => [
    `${hour(h)} – ${hour(h + 1)}`,
    nf.format(n),
  ]);
}

/** Spécification de chartCard pour la touche k (de keyboard-layout) et ses appuis par minute de la journée. */
export function detailCard(k, name, data, minutes) {
  const info = data.byCode.get(k.code) ?? { presses: 0 };
  const cap = el("kbd", "key-cap", k.shown);
  cap.setAttribute("aria-hidden", "true");
  const days = minutes.days;
  const over =
    days === 1
      ? "le seul jour où elle a servi"
      : `moyenne des ${nf.format(days)} jours où elle a servi`;
  const head = el("div", "key-detail-head");
  head.append(el("h3", null, "Appuis selon l'heure"));
  if (days) head.append(el("span", null, `Courbe lissée, ${over}`));
  const body = el("div", "key-detail");
  body.append(tiles(info, data), head);
  const card = {
    title: `Touche ${name}`,
    note: `Total sur la période : ${appuis(info.presses ?? 0)}.`,
    aside: cap,
    body,
    className: "key-detail-card",
  };
  if (!days) {
    body.append(
      el("p", "key-detail-none", "Cette touche n'a pas servi sur la période."),
    );
    return card;
  }
  return {
    ...card,
    label: `Appuis de la touche ${name} selon l'heure de la journée, courbe lissée, ${over} ; le tableau donne les appuis de la période par heure.`,
    headers: ["Heure", "Appuis sur la période"],
    rows: hourRows(minutes.minutes),
    option: densityOption(density(minutes.minutes, days)),
  };
}
