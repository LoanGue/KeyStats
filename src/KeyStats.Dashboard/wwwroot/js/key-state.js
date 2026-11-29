// État de la clé affiché dans l'en-tête : pastilles, boutons et note pour les cas sans déverrouillage.

/**
 * key : dernière réponse lue de /api/key (null si aucune n'a pu l'être). Renvoie ce que l'en-tête
 * montre : locked/open (pastilles), unlock/lock/setup (boutons) et note ({ text, title } ou null).
 */
export function keyHeader(key) {
  const shown = {
    locked: false,
    open: false,
    unlock: false,
    lock: false,
    setup: false,
    note: null,
  };
  if (!key)
    return {
      ...shown,
      note: {
        text: "État du chiffrement inconnu",
        title:
          "L'état du chiffrement n'a pas pu être lu. Les statistiques restent consultables ; il est relu à chaque retour sur cette fenêtre.",
      },
    };
  if (!key.setup)
    return {
      ...shown,
      setup: true,
      note: {
        text: "Chiffrement non configuré",
        title:
          "Tant que le chiffrement n'est pas configuré, seules les statistiques sont enregistrées.",
      },
    };
  if (key.unlocked) return { ...shown, open: true, lock: true };
  const canUnlock = Boolean(key.hello || key.passphrase);
  return {
    ...shown,
    locked: true,
    unlock: canUnlock,
    note: canUnlock
      ? null
      : {
          text: "Aucun déverrouillage disponible",
          title:
            "Ni Windows Hello ni phrase de secours n'est enregistré pour ces données. La page Réglages indique l'état du chiffrement.",
        },
  };
}
