// Jour local de la machine (aaaa-mm-jj) et ses minutes écoulées depuis minuit, changements d'heure compris.

/** Début du jour local, en ms UTC ; un minuit sauté par le changement d'heure donne la première heure qui existe. */
function dayStart(day) {
  const [y, m, d] = day.split("-").map(Number);
  return {
    start: new Date(y, m - 1, d).getTime(),
    next: new Date(y, m - 1, d + 1).getTime(),
  };
}

/** Nombre de minutes du jour local : 1440, ou 1380 et 1500 les jours de changement d'heure. */
export function dayLength(day) {
  const { start, next } = dayStart(day);
  return Math.round((next - start) / 60000);
}

/** Heure murale de la minute écoulée depuis le début du jour local. */
export function wallClock(day, minute) {
  const at = new Date(dayStart(day).start + minute * 60000);
  return { hour: at.getHours(), minute: at.getMinutes() };
}
