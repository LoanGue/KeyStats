// Infobulles des graphiques (charts.js) : suivi de l'axe et repère portant la valeur de l'axe vertical.

import assert from "node:assert/strict";
import { test } from "node:test";

globalThis.document = { documentElement: {} };
globalThis.getComputedStyle = () => ({ getPropertyValue: () => "#000" });
globalThis.matchMedia = () => ({ matches: false });

const { baseOption, scatterPointer, scatterTooltip, valueAxis } =
  await import("../../src/KeyStats.Dashboard/wwwroot/js/charts.js");

test("charts draw in and morph slowly enough to be seen", () => {
  const option = baseOption();
  assert.equal(option.animation, true);
  for (const ms of [option.animationDuration, option.animationDurationUpdate])
    assert.ok(ms >= 600 && ms <= 900, `${ms} ms`);
});

test("the shared tooltip follows the axis with a cross pointer", () => {
  const { tooltip } = baseOption();
  assert.equal(tooltip.trigger, "axis");
  assert.equal(tooltip.axisPointer.type, "cross");
  // Les axes de catégories ou de temps n'affichent pas d'étiquette : l'infobulle les nomme déjà.
  assert.equal(tooltip.axisPointer.label.show, false);
});

test("a value axis labels the pointer at the tenth, in French", () => {
  const label = valueAxis().axisPointer.label;
  assert.equal(label.show, true);
  assert.equal(label.formatter({ value: 47.26 }), "47,3");
});

test("a value axis writes its pointer like its ticks, unless told otherwise", () => {
  const percent = (v) => `${v} %`;
  assert.equal(
    valueAxis({
      axisLabel: { formatter: percent },
    }).axisPointer.label.formatter({ value: 12 }),
    "12 %",
  );
  const own = valueAxis({
    axisLabel: { formatter: percent },
    axisPointer: { label: { formatter: () => "propre" } },
  }).axisPointer.label;
  assert.equal(own.formatter({ value: 12 }), "propre");
  assert.equal(own.show, true);
});

test("a scatter keeps the hovered point's tooltip and its own axis pointers", () => {
  const tooltip = scatterTooltip(baseOption());
  assert.equal(tooltip.trigger, "item");
  assert.equal("axisPointer" in tooltip, false);
  const axis = valueAxis({ axisPointer: scatterPointer }).axisPointer;
  assert.equal(axis.show, true);
  assert.equal(axis.triggerTooltip, false);
  assert.equal(axis.label.show, true);
});
