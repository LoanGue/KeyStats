// Fragment d'adresse et filtres de l'en-tête (route.js, filters.js).

import assert from "node:assert/strict";
import { test } from "node:test";
import {
  filterQuery,
  readFilters,
} from "../../src/KeyStats.Dashboard/wwwroot/js/filters.js";
import { parseRoute } from "../../src/KeyStats.Dashboard/wwwroot/js/route.js";

const read = (query) => readFilters(new URLSearchParams(query));
const known = (id) => ["ensemble", "vitesse"].includes(id);

test("readFilters keeps known period and kind values", () => {
  assert.deepEqual(read("period=month&kind=code"), {
    period: "month",
    kind: "code",
  });
});

test("readFilters drops unknown values and the hidden week period", () => {
  assert.deepEqual(read("period=week&kind=poetry&other=1"), {});
  assert.deepEqual(read("period=decade"), {});
});

test("readFilters ignores app and device ids before options load", () => {
  assert.deepEqual(read("app=3&device=1&period=day"), { period: "day" });
});

test("filterQuery writes the filters in a fixed order, or nothing", () => {
  assert.equal(
    filterQuery({ kind: "prose", period: "year" }),
    "?period=year&kind=prose",
  );
  assert.equal(filterQuery({}), "");
});

test("parseRoute reads the page and its filters", () => {
  assert.deepEqual(parseRoute("#/vitesse?period=all", known, "ensemble"), {
    id: "vitesse",
    filters: { period: "all" },
  });
});

test("parseRoute falls back on an unknown or missing page", () => {
  assert.equal(parseRoute("#/nowhere", known, "ensemble").id, "ensemble");
  assert.equal(parseRoute("", known, "ensemble").id, "ensemble");
  assert.equal(parseRoute("#vitesse", known, "ensemble").id, "vitesse");
});
