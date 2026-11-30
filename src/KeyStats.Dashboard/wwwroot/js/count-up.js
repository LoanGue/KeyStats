// Chiffres clés qui montent jusqu'à leur valeur à l'entrée d'une vue (motion.js), en gardant l'écriture française.

import { nf } from "./format.js";

/** Chiffres clés des pages : tuiles, pointes et médianes en tête de carte. */
export const COUNTED = [
  ".kpi-value",
  ".speed-peak-value",
  ".typos-figure-value",
  ".typos-tile-value",
  ".letters-value",
  ".rhythm-figure strong",
  ".rhythm-overlap-head strong",
  ".key-tile-value",
].join(", ");

export const COUNT_MS = 800;

/** Séparateur des milliers en français (espace fine insécable) et espace insécable. */
const SEPARATOR = String.fromCharCode(0x202f);
const NBSP = String.fromCharCode(0xa0);

/** Nombre écrit en français : « 12 345 », « 96,1 », « 7 ». */
const NUMBER = new RegExp(
  String.raw`\d{1,3}(?:${SEPARATOR}\d{3})+(?:,\d+)?|\d+(?:,\d+)?`,
  "g",
);

/** Durée écrite par duration() : « 42 min », « 3 h », « 1 h 24 min ». */
const DURATION = new RegExp(
  String.raw`^(?:([\d${SEPARATOR}]+)${NBSP}h)?${NBSP}?(?:(\d+)${NBSP}min)?$`,
);

/** Minutes écrites comme duration() : les heures n'apparaissent qu'à partir de 60 min. */
function minutes(total) {
  const h = Math.floor(total / 60);
  const m = total % 60;
  if (!h) return `${m}${NBSP}min`;
  const hours = `${nf.format(h)}${NBSP}h`;
  return m ? `${hours}${NBSP}${m}${NBSP}min` : hours;
}

/** Compte d'une durée en minutes entières, pour que les heures arrivent à leur tour ; null sinon. */
function durationCounter(text) {
  const m = DURATION.exec(text);
  if (!m || (m[1] == null && m[2] == null)) return null;
  const total =
    Number((m[1] ?? "0").replaceAll(SEPARATOR, "")) * 60 + Number(m[2] ?? 0);
  return (p) => (p >= 1 ? text : minutes(Math.floor(total * p)));
}

/** Sortie douce : rapide au départ, lente à l'arrivée. */
export const easeOut = (t) => 1 - (1 - t) ** 3;

/**
 * Écriture de text à l'avancement p (0 à 1) : chaque nombre vaut p fois sa valeur, avec ses décimales
 * et son groupement ; le reste du texte ne change pas, sauf une durée, comptée en minutes. À p = 1,
 * le texte est rendu tel quel. Renvoie null quand text ne contient aucun nombre.
 */
export function counter(text) {
  const duration = durationCounter(text);
  if (duration) return duration;
  const parts = [];
  let last = 0;
  for (const m of text.matchAll(NUMBER)) {
    const [whole, fraction = ""] = m[0].split(",");
    const grouped = whole.includes(SEPARATOR);
    parts.push(text.slice(last, m.index), {
      value: Number(`${whole.replaceAll(SEPARATOR, "")}.${fraction || 0}`),
      format: new Intl.NumberFormat("fr-FR", {
        minimumFractionDigits: fraction.length,
        maximumFractionDigits: fraction.length,
        // Un nombre écrit sans groupement (« 1234 ») le reste en chemin.
        useGrouping: grouped,
      }),
    });
    last = m.index + m[0].length;
  }
  if (!parts.length) return null;
  parts.push(text.slice(last));
  return (p) =>
    p >= 1
      ? text
      : parts
          .map((part) =>
            typeof part === "string"
              ? part
              : part.format.format(round(part.value * p, part.format)),
          )
          .join("");
}

/** Arrondi aux décimales affichées : le format ne doit pas arrondir au-delà de la valeur finale. */
function round(v, format) {
  const k = 10 ** format.resolvedOptions().maximumFractionDigits;
  return Math.floor(v * k) / k;
}

/** Comptes en cours, par nœud de texte : un nouveau compte remplace l'ancien et part du texte final. */
const running = new WeakMap();

/** Textes propres (hors enfants) des chiffres clés de root, prêts à compter. */
function targets(root) {
  return [...root.querySelectorAll(COUNTED)].flatMap((node) =>
    [...node.childNodes].flatMap((child) => {
      if (child.nodeType !== 3) return [];
      const text = running.get(child)?.text ?? child.data;
      const at = counter(text);
      return at ? [{ child, text, at }] : [];
    }),
  );
}

/**
 * Fait monter les chiffres clés de root de zéro à leur valeur, en COUNT_MS. Rien sous
 * prefers-reduced-motion: reduce. Un compte relancé sur le même nœud remplace le précédent.
 */
export function countUp(root) {
  if (globalThis.matchMedia?.("(prefers-reduced-motion: reduce)").matches)
    return;
  const all = targets(root);
  if (!all.length) return;
  const start = performance.now();
  const frame = (now) => {
    const t = Math.min((now - start) / COUNT_MS, 1);
    const mine = all.filter((c) => running.get(c.child) === c);
    for (const c of mine) {
      c.child.data = c.at(t < 1 ? easeOut(t) : 1);
      if (t === 1) running.delete(c.child);
    }
    if (t < 1 && mine.length) requestAnimationFrame(frame);
  };
  for (const c of all) {
    running.set(c.child, c);
    c.child.data = c.at(0);
  }
  requestAnimationFrame(frame);
}
