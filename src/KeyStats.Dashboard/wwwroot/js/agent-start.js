// Bouton Relancer de l'en-tête, affiché quand l'agent est arrêté (POST /api/agent/start).

import { postJson } from "./api.js";

export const FAILED_TITLE =
  "L'agent n'a pas démarré. Il se relance aussi à la prochaine ouverture de session.";

/** Texte et info-bulle du bouton après une réponse ; un échec de la requête compte comme un échec. */
export function startLabel(result) {
  return result && result.agentRunning
    ? { text: "Relancer", title: "" }
    : { text: "Réessayer", title: FAILED_TITLE };
}

/** Un bouton masqué reprend son libellé : un nouvel arrêt ne montre pas l'échec d'avant. */
export function showAgentStart(button, shown) {
  if (!shown) {
    const label = startLabel({ agentRunning: true });
    button.textContent = label.text;
    button.title = label.title;
  }
  button.hidden = !shown;
}

/** Relie le bouton ; onDone relit l'état de l'agent une fois la demande terminée. */
export function initAgentStart(button, onDone) {
  button.addEventListener("click", async () => {
    button.disabled = true;
    button.textContent = "Relance…";
    let result = null;
    try {
      result = await postJson("/api/agent/start", {});
    } catch {
      // Requête refusée ou sans réponse : l'agent est traité comme toujours arrêté.
    }
    const label = startLabel(result);
    button.textContent = label.text;
    button.title = label.title;
    button.disabled = false;
    await onDone();
  });
}

/**
 * Attend que l'agent arrêté par une relance manquée ait rendu son mutex : il peut finir d'écrire après la
 * réponse. readStatus lit /api/status ; vrai dès que l'agent est vu arrêté, faux après tries lectures.
 */
export async function waitAgentStopped(
  readStatus,
  { tries = 30, delayMs = 1000 } = {},
) {
  for (let i = 0; i < tries; i++) {
    try {
      if ((await readStatus()).agentRunning === false) return true;
    } catch {
      // Lecture manquée : on réessaie au tour suivant.
    }
    await new Promise((resolve) => setTimeout(resolve, delayMs));
  }
  return false;
}
