// Répartition des vitesses de la page Vitesse : histogramme des sessions, médiane, pointe et clé de lecture.

import { baseOption, token, valueAxis } from "./charts.js";
import { nf, nf1, sessionCount, wpm } from "./format.js";
import { DHAKAL_2018 } from "./reading-key.js";
import {
  median,
  quantile,
  SPEED_BIN as BIN,
  speedBins,
} from "./speed-stats.js";
import { el } from "./states.js";

function peakAside(peak) {
  const box = el("div", "speed-peak");
  const value = el(
    "div",
    "speed-peak-value",
    peak == null ? "—" : nf.format(Math.round(peak)),
  );
  if (peak != null) value.append(el("span", null, "\u00a0mots/min"));
  box.append(el("div", null, "Pointe"), value);
  return box;
}

const marker = (x, color, type, text, position) => ({
  xAxis: x,
  lineStyle: { color, type, width: type === "solid" ? 2 : 1.5 },
  label: {
    formatter: text,
    position,
    color: token("--text"),
    fontSize: 12,
  },
});

export function distributionCard(sessions) {
  const speeds = sessions.map((s) => s.realWpm);
  const peaks = sessions.map((s) => s.peakWpm).filter((v) => v != null);
  const peak = peaks.length ? peaks.reduce((a, b) => Math.max(a, b)) : null;
  const mid = median(speeds);
  const { lo, counts: bins } = speedBins(speeds);
  // Une tranche vide de plus : avec un seul point, ECharts donnerait à la barre toute la largeur de l'axe.
  const data = [...bins, 0].map((n, i) => [lo + i * BIN + BIN / 2, n]);
  const hi = Math.max(
    lo + data.length * BIN,
    Math.ceil((peak ?? 0) / BIN) * BIN,
  );
  const range = (i) => `${lo + i * BIN} à ${lo + (i + 1) * BIN}\u00a0mots/min`;
  const marks = [
    marker(
      mid,
      token("--text"),
      [4, 4],
      `médiane ${nf.format(Math.round(mid))}`,
      "end",
    ),
  ];
  if (peak != null)
    marks.push(
      marker(peak, token("--chart-peak"), "solid", "pointe", "insideEndTop"),
    );
  return {
    title: "Répartition des vitesses",
    note: "Nombre de sessions par tranche de vitesse ; la pointe est la meilleure fenêtre de 30\u00a0s.",
    aside: peakAside(peak),
    key: {
      sense: "up",
      spread: `la moitié des sessions entre ${nf.format(Math.round(quantile(speeds, 0.25)))} et ${wpm(quantile(speeds, 0.75))}`,
      reference: `${nf1.format(DHAKAL_2018.wpm.mean)}\u00a0±\u00a0${nf1.format(DHAKAL_2018.wpm.sd)}\u00a0mots/min`,
    },
    label: `Histogramme des vitesses par tranche de ${BIN}\u00a0mots/min ; médiane ${wpm(mid)}${peak == null ? "" : `, pointe ${wpm(peak)}`}`,
    headers: ["Vitesse réelle", "Sessions"],
    rows: bins.flatMap((n, i) => (n ? [[range(i), nf.format(n)]] : [])),
    option: {
      ...baseOption(),
      tooltip: {
        ...baseOption().tooltip,
        // La tranche vide ajoutée après la dernière n'a rien à dire.
        formatter: ([{ dataIndex }]) =>
          dataIndex < bins.length
            ? `<b>${range(dataIndex)}</b><br>${sessionCount(bins[dataIndex])}`
            : "",
      },
      xAxis: valueAxis({
        min: peak == null ? lo : Math.min(lo, Math.floor(peak / BIN) * BIN),
        max: hi,
        minInterval: BIN,
        splitLine: { show: false },
      }),
      yAxis: valueAxis({ name: "sessions", minInterval: 1 }),
      series: [
        {
          type: "bar",
          data,
          barWidth: "92%",
          itemStyle: { color: token("--chart"), borderRadius: [4, 4, 0, 0] },
          markLine: {
            symbol: "none",
            silent: true,
            animation: false,
            data: marks,
          },
        },
      ],
    },
  };
}
