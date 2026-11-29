// Lecture du fragment d'adresse « #/page?filtres », sans accès à la page.

import { readFilters } from "./filters.js";

/** Page et filtres d'un fragment ; une page inconnue (isPage faux) devient fallback. */
export function parseRoute(hash, isPage, fallback) {
  const [path, query = ""] = hash.replace(/^#\/?/, "").split("?");
  const id = isPage(path) ? path : fallback;
  return { id, filters: readFilters(new URLSearchParams(query)) };
}
