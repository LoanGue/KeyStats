// Page Rythme : enchaînements qui ralentissent, durées d'appui, doigté AZERTY indicatif (/api/rhythm).

import { getJson } from "./api.js";
import { chartCard, drawCharts } from "./chart-card.js";
import { bigramsCard } from "./rhythm-bigrams.js";
import { fingersCard, flowSection } from "./rhythm-hands.js";
import { holdCard } from "./rhythm-hold.js";
import { regularityCard } from "./rhythm-regularity.js";
import { el, showEmptyPeriod } from "./states.js";
import { unfilteredKeys } from "./typos.js";

/** Rien à montrer : ni appui de caractère, ni enchaînement, ni durée d'appui, ni rythme mesuré. */
const isEmpty = (data) =>
  !data.charPresses &&
  !data.bigrams.length &&
  !data.hold.bins.length &&
  !data.regularity.intervals;

export async function renderRhythm(view, ctx) {
  // Le seuil de pause vient des réglages, facultatif pour la note de la régularité.
  const [data, settings] = await Promise.all([
    getJson(`/api/rhythm${ctx.query}`),
    getJson("/api/settings").catch(() => null),
  ]);
  if (!ctx.isCurrent()) return;
  if (isEmpty(data)) {
    showEmptyPeriod(view, ctx);
    return;
  }
  // Toute la page vient des tables par jour, qui ignorent l'application, la nature et le clavier.
  const footnote = data.dayTablesUnfiltered ? unfilteredKeys : undefined;
  const cards = [
    bigramsCard(data.bigrams),
    holdCard(data.hold, data.charPresses, data.overlaps),
    fingersCard(data.fingers),
  ].map((c) => chartCard({ ...c, footnote }));
  // La régularité, pleine largeur, vient après la paire doigts / enchaînements pour ne pas la séparer.
  const regularity = chartCard({
    ...regularityCard(
      data.regularity,
      settings?.thresholds?.activeGapMs ?? null,
    ),
    footnote,
  });
  const grid = el("div", "chart-grid");
  grid.append(
    ...cards.map((c) => c.section),
    flowSection(data.flow, data.capitals, footnote),
    regularity.section,
  );
  cards.push(regularity);
  view.replaceChildren(grid);
  await drawCharts(cards, ctx.isCurrent);
}
