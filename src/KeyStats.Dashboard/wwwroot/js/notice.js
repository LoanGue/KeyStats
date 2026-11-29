// Avis sous l'en-tête : le résultat d'une demande dont la page a été quittée avant la réponse.
// La zone reste dans le document, vide, pour que les lecteurs d'écran annoncent ce qui y entre.

import { el } from "./states.js";

/**
 * Affiche text dans la zone, avec un bouton Fermer qui la vide ; un nouvel avis remplace le précédent.
 * Le bouton disparu, le focus passe à after (le titre de la page), plutôt que de retomber sur body.
 */
export function showNotice(region, text, after) {
  const close = el("button", "btn btn-sm", "Fermer");
  close.type = "button";
  close.addEventListener("click", () => {
    region.replaceChildren();
    after?.focus();
  });
  region.replaceChildren(el("p", null, text), close);
}
