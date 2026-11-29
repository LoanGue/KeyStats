// Calculs purs de la page Vitesse, sans accès à la page.

/** Largeur d'une tranche de l'histogramme des vitesses, en mots/min. */
export const SPEED_BIN = 5;

/** Médiane de valeurs non vides, sans trier le tableau reçu. */
export function median(values) {
  const s = [...values].sort((a, b) => a - b);
  const mid = s.length >> 1;
  return s.length % 2 ? s[mid] : (s[mid - 1] + s[mid]) / 2;
}

/** Sessions par tranche de width mots/min, de la tranche de la plus lente (début lo)
 * à celle de la plus rapide. speeds n'est jamais vide : la page Vitesse ne trace rien sans session. */
export function speedBins(speeds, width = SPEED_BIN) {
  const fastest = speeds.reduce((a, b) => Math.max(a, b));
  const lo =
    Math.floor(speeds.reduce((a, b) => Math.min(a, b)) / width) * width;
  const counts = Array(Math.floor((fastest - lo) / width) + 1).fill(0);
  for (const v of speeds) counts[Math.floor((v - lo) / width)]++;
  return { lo, counts };
}
