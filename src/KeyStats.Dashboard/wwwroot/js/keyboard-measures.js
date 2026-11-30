// Mesures de la carte de chaleur du clavier, calculées sur les données de /api/keyboard.

import { nf, pct, shortDelay } from "./format.js";
import { DHAKAL_2018 } from "./reading-key.js";

const { holdMs } = DHAKAL_2018;

/**
 * Appuis en dessous desquels un taux de faute, une durée ou une lenteur ne colore pas la touche : sur
 * 50 appuis, une faute pèse au plus 2 points et une médiane ne tient pas à quelques frappes. Une touche
 * rare (« & » tapée trois fois, une faute) reste ainsi hors de l'échelle au lieu de l'écraser.
 */
export const minPresses = 50;

/** Écart à la moyenne des touches : « +12 % », « −8 % ». */
export const gap = (r) => {
  const v = Math.round((r - 1) * 100);
  return `${v > 0 ? "+" : v < 0 ? "−" : ""}${nf.format(Math.abs(v))} %`;
};

/**
 * Mesures du sélecteur. value(k, data) : nombre, ou null sans mesure ; text : sa forme lisible ;
 * root : niveaux sur la racine carrée, de zéro au maximum (des appuis très inégaux restent distinguables) ;
 * sinon, niveaux sur le logarithme, pour que 10 % se détache de 1 %, et seulement pour les touches
 * d'au moins minPresses appuis ; warm : rampe chaude, pour les mesures où une valeur élevée est un défaut.
 */
export const measures = {
  appuis: {
    label: "Appuis",
    legend: "Nombre d'appuis",
    help: "Nombre d'appuis par touche sur la période.",
    value: (k) => k.presses ?? 0,
    text: (v) => `${nf.format(v)} appui${v > 1 ? "s" : ""}`,
    root: true,
  },
  part: {
    label: "% du total",
    legend: "Part du total",
    help: "Part de chaque touche dans l'ensemble des appuis.",
    value: (k, data) => (k.presses ?? 0) / data.presses,
    text: pct,
    root: true,
  },
  faute: {
    label: "Taux de faute",
    legend: "Taux de faute",
    help: "Part des caractères de prose tapés sur cette touche à la place d'un autre, ou en trop.",
    value: (k) => k.errorRate ?? null,
    text: pct,
    warm: true,
  },
  duree: {
    label: "Durée d'appui",
    legend: "Durée d'appui médiane",
    help: "Temps médian entre l'enfoncement et le relâchement de la touche.",
    value: (k) => k.holdMs ?? null,
    text: shortDelay,
    // Clé de lecture, comme la carte du rythme : quartiles des touches qui écrivent, modificateurs exclus ; le
    // repère publié est une durée d'appui moyenne par personne, du même ordre que la médiane de ces touches.
    key: (data) => ({
      sense: "↓ un peu plus court chez les plus rapides",
      spread:
        data.holdQ1Ms == null
          ? null
          : `la moitié des appuis des touches qui écrivent entre ${shortDelay(data.holdQ1Ms)} et ${shortDelay(data.holdQ3Ms)}`,
      reference: `${nf.format(Math.round(holdMs.mean))}\u00a0±\u00a0${nf.format(Math.round(holdMs.sd))}\u00a0ms en moyenne par personne`,
    }),
  },
  lenteur: {
    label: "Lenteur",
    legend: "Lenteur",
    help: `Délai médian avant cette touche, comparé à la moyenne des touches d'au moins ${minPresses} appuis.`,
    value: (k, data) =>
      k.delayMs != null && data.meanDelay ? k.delayMs / data.meanDelay : null,
    text: (r) => `${gap(r)} par rapport à la moyenne`,
    warm: true,
  },
};

/**
 * Données de la route, avec la moyenne des délais médians et les touches rangées par code. La moyenne
 * ne compte que les touches d'au moins minPresses appuis, s'il y en a : une touche rare ne la déplace pas.
 */
export function prepare(data) {
  const measured = data.keys.filter((k) => k.delayMs != null);
  const steady = measured.filter((k) => k.presses >= minPresses);
  const delays = (steady.length ? steady : measured).map((k) => k.delayMs);
  return {
    ...data,
    meanDelay: delays.length
      ? delays.reduce((a, b) => a + b, 0) / delays.length
      : null,
    byCode: new Map(data.keys.map((k) => [k.code, k])),
  };
}
