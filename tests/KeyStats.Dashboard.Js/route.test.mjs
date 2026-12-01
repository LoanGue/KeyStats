// Fragment d'adresse et filtres de l'en-tête (route.js, filters.js).
// filters.js garde la liste chargée en état de module : chaque test qui la lit ou la charge prend sa propre
// instance du module, donc l'ordre des tests ne compte pas.

import assert from "node:assert/strict";
import { test } from "node:test";
import {
  filterQuery,
  optionsQuery,
} from "../../src/KeyStats.Dashboard/wwwroot/js/filters.js";
import {
  parseRoute,
  routeParams,
} from "../../src/KeyStats.Dashboard/wwwroot/js/route.js";

const filtersUrl = new URL(
  "../../src/KeyStats.Dashboard/wwwroot/js/filters.js",
  import.meta.url,
);
let instances = 0;
/** Nouvelle instance de filters.js, sans liste chargée. */
const fresh = () => import(`${filtersUrl.href}?instance=${++instances}`);
const reader = (filters) => (query) =>
  filters.readFilters(new URLSearchParams(query));
const known = (id) => ["ensemble", "vitesse"].includes(id);

test("readFilters keeps a known period and drops the former kind filter", async () => {
  const read = reader(await fresh());
  assert.deepEqual(read("period=month&kind=code"), { period: "month" });
});

test("readFilters drops unknown values and the hidden week period", async () => {
  const read = reader(await fresh());
  assert.deepEqual(read("period=week&other=1"), {});
  assert.deepEqual(read("period=decade"), {});
});

test("readFilters ignores app and device ids before options load", async () => {
  const read = reader(await fresh());
  assert.deepEqual(read("app=3&device=1&period=day"), { period: "day" });
});

test("filterQuery writes the filters in a fixed order, or nothing", () => {
  assert.equal(
    filterQuery({ device: "2", period: "year" }),
    "?period=year&device=2",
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

test("optionsQuery keeps the raw filters of the address, in a fixed order", () => {
  assert.equal(
    optionsQuery(routeParams("#/vitesse?device=2&kind=code&app=9&period=all")),
    "?period=all&app=9&device=2",
  );
  assert.equal(optionsQuery(routeParams("#/vitesse")), "");
});

test("loadOptions follows the filters of the address and keeps the list until they change", async (t) => {
  const filters = await fresh();
  const { appName, loadOptions } = filters;
  const read = reader(filters);
  const asked = [];
  const answers = {
    "/api/filters?period=day": {
      status: 200,
      body: { apps: [{ id: 1, name: "Visual Studio Code" }], devices: [] },
    },
    "/api/filters?period=all": {
      status: 200,
      body: {
        apps: [
          { id: 1, name: "Visual Studio Code" },
          { id: 2, name: "winword" },
        ],
        devices: [],
      },
    },
    "/api/filters?period=decade": { status: 400, body: "" },
    "/api/filters": { status: 200, body: { apps: [], devices: [] } },
  };
  t.mock.method(globalThis, "fetch", async (path) => {
    asked.push(path);
    const { status, body } = answers[path];
    return {
      ok: status === 200,
      status,
      json: async () => body,
      text: async () => "",
    };
  });

  await loadOptions(routeParams("#/ensemble?period=day"));
  await loadOptions(routeParams("#/vitesse?period=day"));
  assert.deepEqual(asked, ["/api/filters?period=day"]);
  assert.equal(appName(2), "Application 2");

  await loadOptions(routeParams("#/ensemble?period=all"));
  assert.equal(appName(2), "winword");
  assert.deepEqual(read("period=all&app=2"), { period: "all", app: "2" });

  const options = await loadOptions(routeParams("#/ensemble?period=decade"));
  assert.deepEqual(options.apps, []);
  assert.deepEqual(asked.slice(2), [
    "/api/filters?period=decade",
    "/api/filters",
  ]);
});

test("loadOptions keeps the latest request when an older answer arrives last", async (t) => {
  const { appName, loadOptions } = await fresh();
  const pending = {};
  t.mock.method(globalThis, "fetch", (path) => {
    const apps = path.endsWith("year")
      ? [{ id: 7, name: "Ancienne" }]
      : [{ id: 7, name: "Récente" }];
    return new Promise((resolve) => {
      pending[path] = () =>
        resolve({
          ok: true,
          status: 200,
          json: async () => ({ apps, devices: [] }),
          text: async () => "",
        });
    });
  });
  const older = loadOptions(routeParams("#/ensemble?period=year"));
  const newer = loadOptions(routeParams("#/ensemble?period=month"));
  pending["/api/filters?period=month"]();
  await newer;
  pending["/api/filters?period=year"]();
  await older;
  assert.equal(appName(7), "Récente");
});

test("loadOptions drops a late answer once the view went back to a cached list", async (t) => {
  const { appName, loadOptions } = await fresh();
  const pending = {};
  t.mock.method(globalThis, "fetch", (path) => {
    const apps = [
      { id: 8, name: path.endsWith("day") ? "Liste du jour" : "Liste tardive" },
    ];
    return new Promise((resolve) => {
      pending[path] = () =>
        resolve({
          ok: true,
          status: 200,
          json: async () => ({ apps, devices: [] }),
          text: async () => "",
        });
    });
  });
  const first = loadOptions(routeParams("#/ensemble?period=day"));
  pending["/api/filters?period=day"]();
  await first;
  const late = loadOptions(routeParams("#/ensemble?period=year&device=5"));
  await loadOptions(routeParams("#/ensemble?period=day"));
  pending["/api/filters?period=year&device=5"]();
  await late;
  assert.equal(appName(8), "Liste du jour");
});
