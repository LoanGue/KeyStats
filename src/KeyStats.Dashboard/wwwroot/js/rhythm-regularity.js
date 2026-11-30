// Carte « Régularité » de la page Rythme : accrocs au milieu des mots, hésitations avant un mot, dispersion.

import { baseOption, token, valueAxis } from "./charts.js";
import { dayLong, dayTick, nf, nf1, pct, shortDelay } from "./format.js";
import { figure } from "./rhythm-hold.js";
import { readingKey } from "./reading-key.js";
import { el } from "./states.js";

const dateOf = (iso) => new Date(`${iso}T12:00:00`);
const rate = (n, of) => (of ? pct(n / of) : "—");
const spread = (v) =>
  v == null ? "—" : `± ${nf.format(Math.round(v * 100))} %`;

function figures(g) {
  const box = el("div", "rhythm-figures");
  box.append(
    figure("Accrocs", rate(g.hitches, g.intervals)),
    figure("Hésitations avant un mot", rate(g.hesitations, g.wordStarts)),
    figure("Écart habituel", spread(g.spread)),
    readingKey({ sense: "↓ plus bas = mieux, pour les trois" }),
  );
  return box;
}

function option(days) {
  const value = (d) =>
    d.hitchRate == null ? null : Math.round(d.hitchRate * 1000) / 10;
  return {
    ...baseOption(),
    tooltip: {
      ...baseOption().tooltip,
      formatter: ([p]) => {
        const d = days[p.dataIndex];
        const text =
          d.hitchRate == null
            ? "pas de rythme mesuré"
            : `${pct(d.hitchRate)} d'accrocs<br>écart ${spread(d.spread)}`;
        return `<b>${dayLong.format(dateOf(d.day))}</b><br>${text}`;
      },
    },
    xAxis: {
      type: "category",
      boundaryGap: false,
      data: days.map((d) => d.day),
      axisLine: { lineStyle: { color: token("--border-strong") } },
      axisTick: { show: false },
      axisLabel: {
        color: token("--muted"),
        fontSize: 12,
        hideOverlap: true,
        formatter: (v) => dayTick.format(dateOf(v)),
      },
    },
    yAxis: valueAxis({
      name: "% d'accrocs",
      min: 0,
      axisLabel: { formatter: (v) => nf1.format(v) },
    }),
    series: [
      {
        type: "line",
        data: days.map(value),
        connectNulls: false,
        showSymbol: days.length <= 31,
        symbolSize: 5,
        lineStyle: { color: token("--chart"), width: 2 },
        itemStyle: { color: token("--chart") },
        areaStyle: { color: token("--chart-area"), opacity: 0.6 },
      },
    ],
  };
}

/** Seuil de pause des réglages, s'il a pu être lu : au-delà, un arrêt ne compte ni comme accroc ni comme hésitation. */
const pauses = (pauseMs) =>
  pauseMs == null
    ? "Les arrêts plus longs que le seuil de pause des Réglages ne comptent pas."
    : `Les arrêts de plus de ${shortDelay(pauseMs)} (seuil de pause des Réglages) ne comptent pas.`;

export function regularityCard(g, pauseMs) {
  const card = {
    title: "Régularité",
    note:
      "Un accroc est un arrêt au milieu d'un mot au moins trois fois plus long que l'intervalle médian de la session, " +
      `400 ms au minimum ; une hésitation, le même arrêt avant la première lettre d'un mot. ${pauses(pauseMs)} ` +
      "L'écart habituel dit de combien les intervalles s'éloignent d'ordinaire de la médiane, à 10 % près environ. " +
      "Seules les sessions de texte comptent, pas celles de code ni les mixtes. " +
      "Les jours enregistrés avant cette règle gardent leurs anciennes valeurs jusqu'à un recalcul de l'historique depuis le brut.",
    className: "rhythm-regularity",
    wide: true,
  };
  if (!g.intervals)
    return {
      ...card,
      empty:
        "Aucun rythme mesuré sur cette période : il faut une session de texte d'au moins 20 enchaînements dans des mots. " +
        "Les jours plus anciens que la mesure se remplissent par un recalcul de l'historique depuis le brut.",
    };
  const days = g.days;
  return {
    ...card,
    aside: figures(g),
    label: `Accrocs par jour, ${rate(g.hitches, g.intervals)} sur la période`,
    headers: ["Jour", "Enchaînements dans un mot", "Accrocs", "Écart habituel"],
    rows: days
      .filter((d) => d.intervals)
      .map((d) => [
        dayLong.format(dateOf(d.day)),
        nf.format(d.intervals),
        pct(d.hitchRate),
        spread(d.spread),
      ]),
    option: option(days),
  };
}
