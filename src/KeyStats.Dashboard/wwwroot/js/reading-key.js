// Clé de lecture d'un chiffre clé : le sens dans lequel il vaut mieux, sa dispersion chez l'utilisateur, un repère publié.

import { el } from "./states.js";

/**
 * Repères publiés : moyenne et écart type entre participants. Source : Dhakal, Feit, Kristensson et Oulasvirta,
 * « Observations on Typing from 136 Million Keystrokes », CHI 2018,
 * https://userinterfaces.aalto.fi/136Mkeystrokes/resources/chi-18-analysis.pdf. 168 960 participants recopient
 * 15 phrases anglaises : c'est une copie, pas de la frappe libre. Vitesse et durée d'appui : section « Performance
 * Measures » ; chevauchement : section « Rollover Behaviour ». Chiffres relus dans l'article, aucun autre repris.
 */
export const DHAKAL_2018 = {
  wpm: { mean: 51.56, sd: 20.2 },
  holdMs: { mean: 116.24, sd: 23.88 },
  rollover: { mean: 0.25, sd: 0.17 },
};

/** Ce que vaut le repère, lu en infobulle et par les lecteurs d'écran. */
export const SOURCE =
  "Dhakal et al., CHI 2018 : moyenne ± écart type de 168 960 personnes recopiant des phrases anglaises, en copie et non en frappe libre.";

const SENSE = { up: "↑ plus haut = mieux", down: "↓ plus bas = mieux" };

/**
 * Écart type pondéré autour de la moyenne pondérée, comme /api/overview : chaque valeur pèse comme dans
 * la moyenne affichée (weights, 1 par défaut). null sous deux valeurs.
 */
export function sd(values, weights = values.map(() => 1)) {
  const total = weights.reduce((a, b) => a + b, 0);
  if (values.length < 2 || total <= 0) return null;
  const mean = values.reduce((a, v, i) => a + v * weights[i], 0) / total;
  const squares = values.reduce(
    (a, v, i) => a + weights[i] * (v - mean) ** 2,
    0,
  );
  return Math.sqrt(squares / total);
}

/**
 * Lignes sous un chiffre clé. sense : "up", "down" ou un texte ; spread : dispersion déjà écrite
 * (« ± 9 mots/min d'une session à l'autre ») ; reference : repère déjà écrit (« 51,6 ± 20,2 mots/min »).
 * Une partie absente est omise.
 */
export function readingKey({ sense, spread, reference }) {
  const box = el("p", "reading-key");
  if (sense) box.append(el("span", "reading-sense", SENSE[sense] ?? sense));
  if (spread) box.append(el("span", null, spread));
  if (reference) {
    const ref = el("span", "reading-ref", `Repère publié : ${reference}`);
    ref.title = SOURCE;
    ref.append(el("span", "sr-only", ` (${SOURCE})`));
    box.append(ref);
  }
  return box;
}
