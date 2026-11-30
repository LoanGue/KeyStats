// Lecture du fragment d'adresse « #/page?filtres », sans accès à la page.

import { readFilters } from "./filters.js";

const split = (hash) => hash.replace(/^#\/?/, "").split("?");

/** Paramètres d'un fragment, avant tri des valeurs connues. */
export const routeParams = (hash) => new URLSearchParams(split(hash)[1] ?? "");

/** Page et filtres d'un fragment ; une page inconnue (isPage faux) devient fallback. */
export function parseRoute(hash, isPage, fallback) {
  const [path] = split(hash);
  const id = isPage(path) ? path : fallback;
  return { id, filters: readFilters(routeParams(hash)) };
}
