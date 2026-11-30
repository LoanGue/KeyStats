// Transitions de la vue (motion.css) : estompage pendant un rechargement, puis entrée du nouveau contenu.

import { countUp } from "./count-up.js";

/** Cartes décalées au plus : au-delà, elles entrent avec la dernière, la lecture n'attend pas. */
export const MAX_STAGGER = 5;
/** Durée après laquelle les classes d'entrée sont retirées : un rendu partiel ne rejoue pas l'animation. */
export const ENTRANCE_MS = 600;

const ENTER = ["view-enter-page", "view-enter-swap"];
const timers = new WeakMap();

/** Rechargement de la même page (filtre, nouvel essai) : l'ancien contenu reste, estompé. */
export function markRefreshing(view) {
  view.classList.add("view-refreshing");
}

/**
 * Nouveau contenu en place. page vrai : arrivée sur une page, les cartes entrent l'une après
 * l'autre ; sinon, le contenu apparaît d'un fondu. Dans les deux cas, les chiffres clés montent
 * jusqu'à leur valeur (count-up.js).
 */
export function playEntrance(view, page) {
  clearTimeout(timers.get(view));
  view.classList.remove("view-refreshing", ...ENTER);
  if (page)
    view.querySelectorAll(".card").forEach((card, i) => {
      card.style.setProperty("--enter-i", String(Math.min(i, MAX_STAGGER)));
    });
  // Lecture de mise en page : l'animation repart même si la classe vient d'être retirée.
  void view.offsetWidth;
  view.classList.add(page ? ENTER[0] : ENTER[1]);
  countUp(view);
  timers.set(
    view,
    setTimeout(() => view.classList.remove(...ENTER), ENTRANCE_MS),
  );
}
