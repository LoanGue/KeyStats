// Détail d'une touche de la page Clavier : mesures de la période et appuis minute par minute (/api/keyboard/minutes).

import { baseOption, token, valueAxis } from "./charts.js";
import { dayLong, nf, pct, shortDelay } from "./format.js";
import { gap, measures } from "./keyboard-measures.js";
import { dayLength, wallClock } from "./local-day.js";
import { el } from "./states.js";

const appuis = measures.appuis.text;
const hour = (h) => `${h} h`;
// Les minutes de l'API sont écoulées depuis le début du jour local : un jour de changement d'heure
// en compte 1380 ou 1500, et l'heure affichée est l'heure murale.
const clock = (day, minute) => {
  const t = wallClock(day, minute);
  return `${hour(t.hour)} ${String(t.minute).padStart(2, "0")}`;
};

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

/** Appuis de chaque minute du jour, zéros compris : une minute sans appui n'est pas un trou. */
export function minuteSeries(day, minutes) {
  const last = minutes.length ? minutes[minutes.length - 1].minute : 0;
  const length = Math.max(dayLength(day), last + 1);
  const values = new Array(length).fill(0);
  for (const m of minutes) values[m.minute] = m.presses;
  return values.map((p, i) => [i, p]);
}

/** Minutes écoulées où l'horloge murale marque 0 h, 6 h, 12 h et 18 h, puis la fin du jour. */
export function sixHours(day, length) {
  const marks = [];
  for (let m = 0; m < length; m += 15) {
    const t = wallClock(day, m);
    if (t.minute === 0 && t.hour % 6 === 0) marks.push(m);
  }
  return [...marks, length];
}

function minuteOption(day, points, length) {
  const base = baseOption();
  const muted = token("--muted");
  return {
    ...base,
    grid: { ...base.grid, top: 16 },
    xAxis: {
      type: "value",
      min: 0,
      max: length,
      axisLine: { lineStyle: { color: token("--border-strong") } },
      axisTick: { show: false },
      splitLine: { show: false },
      axisLabel: {
        color: muted,
        fontSize: 12,
        customValues: sixHours(day, length),
        formatter: (m) =>
          m >= length ? hour(24) : hour(wallClock(day, m).hour),
      },
    },
    yAxis: valueAxis({ minInterval: 1 }),
    tooltip: {
      ...base.tooltip,
      trigger: "axis",
      formatter: (items) =>
        `<b>${clock(day, items[0].value[0])}</b><br>${appuis(items[0].value[1])}`,
    },
    series: [
      {
        type: "line",
        data: points,
        showSymbol: false,
        lineStyle: { color: token("--chart"), width: 1.5 },
        itemStyle: { color: token("--chart") },
      },
    ],
  };
}

/** Appuis de chaque heure écoulée, nommée par son heure murale, pour le tableau masqué du graphique. */
export function hourRows(day, minutes) {
  const hours = new Map();
  for (const m of minutes) {
    const h = Math.floor(m.minute / 60);
    hours.set(h, (hours.get(h) ?? 0) + m.presses);
  }
  const seen = new Set();
  return [...hours].map(([h, n]) => {
    const wall = wallClock(day, h * 60).hour;
    const again = seen.has(wall);
    seen.add(wall);
    const name = `${hour(wall)} – ${hour(wall + 1)}`;
    return [again ? `${name} (heure répétée)` : name, nf.format(n)];
  });
}

/** Spécification de chartCard pour la touche k (de keyboard-layout) et ses minutes. */
export function detailCard(k, name, data, minutes, footnote) {
  const info = data.byCode.get(k.code) ?? { presses: 0 };
  const cap = el("kbd", "key-cap", k.shown);
  cap.setAttribute("aria-hidden", "true");
  const day =
    minutes.day && dayLong.format(new Date(`${minutes.day}T12:00:00`));
  const head = el("div", "key-detail-head");
  head.append(el("h3", null, "Appuis par minute"));
  if (day)
    head.append(el("span", null, `${day}, dernier jour où elle a servi`));
  const body = el("div", "key-detail");
  body.append(tiles(info, data), head);
  const card = {
    title: `Touche ${name}`,
    note: `Total sur la période : ${appuis(info.presses ?? 0)}.`,
    aside: cap,
    body,
    className: "key-detail-card",
    footnote,
  };
  if (!minutes.day) {
    body.append(
      el("p", "key-detail-none", "Cette touche n'a pas servi sur la période."),
    );
    return card;
  }
  const points = minuteSeries(minutes.day, minutes.minutes);
  return {
    ...card,
    label: `Appuis de la touche ${name} minute par minute, ${day} ; le tableau donne les appuis par heure.`,
    headers: ["Heure", "Appuis"],
    rows: hourRows(minutes.day, minutes.minutes),
    option: minuteOption(minutes.day, points, points.length),
  };
}
