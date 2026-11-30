// Page Fautes : précision, fautes les plus fréquentes et manière de les corriger (/api/typos).

import { getJson } from "./api.js";
import { chartCard, drawCharts } from "./chart-card.js";
import { el, showEmptyPeriod } from "./states.js";
import { costCard, deletionCard } from "./typos-cost.js";
import { total, typesCard } from "./typos-correction.js";
import { accentsCard, accuracyCard, pairsCard } from "./typos-text.js";

/** Rien à montrer : ni prose dans les sessions retenues, ni faute, ni effacement. */
const isEmpty = (data) =>
  !data.days.some((d) => d.typed) &&
  !data.pairs.length &&
  !total(data.types) &&
  !total(data.deletion);

export async function renderTypos(view, ctx) {
  const data = await getJson(`/api/typos${ctx.query}`);
  if (!ctx.isCurrent()) return;
  if (isEmpty(data)) {
    showEmptyPeriod(view, ctx);
    return;
  }
  const cards = [
    accuracyCard(data),
    pairsCard(data.pairs),
    accentsCard(data.accents),
    typesCard(data.types, data.delay),
    costCard(data.cost),
    deletionCard(data.deletion),
  ].map(chartCard);
  const grid = el("div", "chart-grid");
  grid.append(...cards.map((c) => c.section));
  view.replaceChildren(grid);
  await drawCharts(cards, ctx.isCurrent);
}
