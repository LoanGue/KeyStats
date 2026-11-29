// Avis sous l'en-tête : le résultat d'une demande dont la page a été quittée avant la réponse.
// La zone reste dans le document, vide, pour que les lecteurs d'écran annoncent ce qui y entre.

import { el } from "./states.js";

/** Affiche text dans la zone, avec un bouton Fermer qui la vide ; un nouvel avis remplace le précédent. */
export function showNotice(region, text) {
  const close = el("button", "btn btn-sm", "Fermer");
  close.type = "button";
  close.addEventListener("click", () => region.replaceChildren());
  region.replaceChildren(el("p", null, text), close);
}
