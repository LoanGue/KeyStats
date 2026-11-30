// Graphiques de la page Vitesse tirés des sessions : nuage et médiane glissante, précision.
// La répartition des vitesses vit dans speed-distribution.js.

import { legend } from "./chart-card.js";
import {
  baseOption,
  pointerLabel,
  scatterPointer,
  scatterTooltip,
  token,
  valueAxis,
} from "./charts.js";
import { appName } from "./filters.js";
import {
  dayLong,
  dayTick,
  duration,
  escapeHtml,
  nf,
  pct,
  sessionCount,
  wpm,
} from "./format.js";
import { median } from "./speed-stats.js";

const WINDOW = 10; // sessions de la médiane glissante
const HOUR = 3600000;
const DAY = 24 * HOUR;

const when = new Intl.DateTimeFormat("fr-FR", {
  weekday: "short",
  day: "numeric",
  month: "short",
  hour: "2-digit",
  minute: "2-digit",
});
const hourTick = new Intl.DateTimeFormat("fr-FR", {
  hour: "2-digit",
  minute: "2-digit",
});
const round1 = (v) => Math.round(v * 10) / 10;

/** Infobulle d'une session : « date · application », puis le détail. */
export const sessionTip = (s, detail) =>
  `<b>${escapeHtml(`${when.format(s.startMs)} · ${appName(s.appId)}`)}</b><br>${detail}`;

/** Regroupe des valeurs par clé, dans l'ordre des clés. */
function groups(items, keyOf) {
  const map = new Map();
  for (const item of items) {
    const key = keyOf(item);
    if (!map.has(key)) map.set(key, []);
    map.get(key).push(item);
  }
  return map;
}

// Sur moins de deux jours, l'heure ; minuit porte la date pour lever l'ambiguïté.
const hourOrDay = (v) => {
  const d = new Date(v);
  return d.getHours() || d.getMinutes()
    ? hourTick.format(v)
    : dayTick.format(v);
};

const xTime = (formatter, extra) => ({
  type: "time",
  axisPointer: {
    ...scatterPointer,
    label: pointerLabel({ formatter: ({ value }) => when.format(value) }),
  },
  axisLine: { lineStyle: { color: token("--border-strong") } },
  axisTick: { show: false },
  splitLine: { show: false },
  axisLabel: {
    color: token("--muted"),
    fontSize: 12,
    hideOverlap: true,
    formatter,
  },
  ...extra,
});

export function sessionsCard(sessions) {
  const points = sessions.map((s) => [s.startMs, round1(s.realWpm)]);
  const rolling = sessions.map((s, i) => {
    const last = sessions.slice(Math.max(0, i - WINDOW + 1), i + 1);
    return [s.startMs, round1(median(last.map((x) => x.realWpm)))];
  });
  const first = sessions[0].startMs;
  const lastStart = sessions[sessions.length - 1].startMs;
  const span = lastStart - first;
  const days = groups(sessions, (s) => new Date(s.startMs).toDateString());
  const base = baseOption();
  return {
    wide: true,
    title: "Sessions et médiane glissante",
    note: `Chaque point est une session ; la ligne suit la médiane des ${WINDOW} dernières sessions.`,
    aside: legend([
      ["Session", "dot", "--chart-session"],
      ["Médiane glissante", "line", "--chart-median"],
    ]),
    label: `Vitesse réelle de ${sessionCount(sessions.length)} et médiane glissante des ${WINDOW} dernières`,
    headers: ["Jour", "Sessions", "Vitesse réelle médiane"],
    rows: [...days.values()].map((day) => [
      dayLong.format(day[0].startMs),
      nf.format(day.length),
      wpm(median(day.map((s) => s.realWpm))),
    ]),
    option: {
      ...base,
      tooltip: scatterTooltip(base),
      // Une session seule ou une période très courte : une heure de marge de chaque côté.
      xAxis:
        span < 2 * DAY
          ? xTime(
              hourOrDay,
              span < HOUR ? { min: first - HOUR, max: lastStart + HOUR } : {},
            )
          : xTime((v) => dayTick.format(v)),
      yAxis: valueAxis({
        name: "mots/min",
        scale: true,
        axisPointer: scatterPointer,
      }),
      series: [
        {
          type: "scatter",
          data: points,
          symbolSize: 7,
          itemStyle: { color: token("--chart-session"), opacity: 0.85 },
          tooltip: {
            formatter: ({ dataIndex }) => {
              const s = sessions[dataIndex];
              return sessionTip(
                s,
                `${wpm(s.realWpm)} · ${duration(s.durationMs)}`,
              );
            },
          },
        },
        {
          type: "line",
          data: rolling,
          showSymbol: false,
          z: 3,
          lineStyle: { color: token("--chart-median"), width: 2.5 },
          itemStyle: { color: token("--chart-median") },
          tooltip: { show: false },
        },
      ],
    },
  };
}

export function accuracyCard(sessions) {
  const prose = sessions.filter((s) => s.accuracy != null);
  const card = {
    title: "Vitesse en fonction de la précision",
    note: "Une session de texte par point. Plus à droite : moins de corrections.",
  };
  if (!prose.length)
    return {
      ...card,
      empty:
        "Aucune session de texte sur cette période : la précision ne se mesure que sur le texte, pas sur le code.",
    };
  const bands = groups(
    [...prose].sort((a, b) => a.accuracy - b.accuracy),
    (s) => Math.min(99, Math.floor(s.accuracy * 100)),
  );
  return {
    ...card,
    label: `Vitesse réelle selon la précision, ${sessionCount(prose.length)} de texte`,
    headers: ["Précision", "Sessions", "Vitesse réelle médiane"],
    rows: [...bands].map(([band, list]) => [
      `${band} à ${band + 1}\u202f%`,
      nf.format(list.length),
      wpm(median(list.map((s) => s.realWpm))),
    ]),
    option: {
      ...baseOption(),
      tooltip: scatterTooltip(baseOption()),
      grid: { left: 8, right: 16, top: 32, bottom: 28, containLabel: true },
      xAxis: valueAxis({
        name: "précision (%) →",
        nameLocation: "end",
        nameGap: 0,
        nameTextStyle: {
          color: token("--muted"),
          fontSize: 12,
          align: "right",
          verticalAlign: "top",
          padding: [26, 0, 0, 0],
        },
        // Début automatique ; la fin arrondie à la graduation suivante afficherait 102 %.
        scale: true,
        max: 100,
        splitLine: { show: false },
        axisPointer: scatterPointer,
      }),
      yAxis: valueAxis({
        name: "mots/min",
        scale: true,
        axisPointer: scatterPointer,
      }),
      series: [
        {
          type: "scatter",
          data: prose.map((s) => [round1(s.accuracy * 100), round1(s.realWpm)]),
          symbolSize: 7,
          itemStyle: { color: token("--chart"), opacity: 0.7 },
          tooltip: {
            formatter: ({ dataIndex }) => {
              const s = prose[dataIndex];
              return sessionTip(
                s,
                `${pct(s.accuracy)} de précision · ${wpm(s.realWpm)}`,
              );
            },
          },
        },
      ],
    },
  };
}
