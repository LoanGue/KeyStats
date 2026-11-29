// Carte « Export CSV » : fichiers de statistiques en clair, écrits par /api/export dans un dossier choisi
// dans la fenêtre de Windows. La page ne donne que la période, les filtres et les fichiers voulus. Le
// détail touche par touche, déchiffré depuis le brut, demande le déverrouillage et l'accord explicite
// donné dans l'avertissement : le fichier écrit n'est pas chiffré.

import { postJson } from "./api.js";
import {
  button,
  dateField,
  isoDay,
  settingsCard,
  statusLine,
} from "./settings-card.js";
import { el } from "./states.js";

let serial = 0;

const texts = {
  picking:
    "Choisissez le dossier dans la fenêtre de Windows. Elle peut s'ouvrir derrière cette fenêtre.",
  none: "Cochez au moins un type de données.",
  consent:
    "Pour exporter le détail touche par touche, cochez d'abord la case de l'avertissement.",
  locked: "Déverrouillez d'abord les données détaillées, puis réessayez.",
  dates: "Indiquez deux dates dans l'ordre, la seconde au plus aujourd'hui.",
  invalid: "Ce dossier ne convient pas : choisissez un dossier existant.",
  failed:
    "L'export a échoué. Vérifiez que le dossier est accessible en écriture, puis réessayez.",
};

const failure = (error) =>
  error.status
    ? `La demande a échoué (erreur ${error.status}). Réessayez.`
    : "Le tableau de bord n'a pas répondu. Réessayez.";

function checkbox(label, checked) {
  const row = el("label", "settings-check");
  const input = el("input");
  input.type = "checkbox";
  input.checked = checked;
  row.append(input, label);
  return { row, input };
}

/** Avertissement du détail touche par touche, avec la case qui vaut accord. */
function warning(id) {
  const box = el("div", "settings-warning");
  box.id = `export-warning-${id}`;
  box.hidden = true;
  const text = el(
    "p",
    null,
    "Ce fichier n'est pas chiffré. Il contient chaque touche tapée sur la période, donc le texte que vous avez écrit, hors applications exclues et champs de mot de passe détectés. Toute personne ou application qui accède au dossier peut le lire. Vous en êtes responsable : rangez-le en lieu sûr et supprimez-le quand il ne sert plus.",
  );
  const consent = checkbox(
    "J'ai compris : le fichier est en clair et j'en suis responsable.",
    false,
  );
  box.append(text, consent.row);
  return { box, consent: consent.input };
}

/** ctx : contexte de la page (filtres de l'en-tête, état de la clé, déverrouillage). */
export function exportCard(ctx) {
  const id = ++serial;
  const { section } = settingsCard(
    "Export CSV",
    "Un fichier par type de données, dans le dossier de votre choix.",
  );

  const period = el("label", "settings-select");
  const label = el("span", "settings-label", "Période");
  const select = el("select");
  for (const [value, text] of [
    ["all", "Tout l'historique"],
    ["filters", "Période des filtres"],
    ["custom", "Personnalisée…"],
  ]) {
    const option = el("option", null, text);
    option.value = value;
    select.append(option);
  }
  period.append(label, select);

  const today = new Date();
  const monthAgo = new Date(today);
  monthAgo.setDate(today.getDate() - 29);
  const from = dateField("Du", isoDay(monthAgo), isoDay(today));
  const to = dateField("Au", isoDay(today), isoDay(today));
  const range = el("div", "settings-range");
  range.id = `export-range-${id}`;
  range.append(from.row, to.row);
  range.hidden = true;
  select.setAttribute("aria-controls", range.id);
  select.addEventListener("change", () => {
    range.hidden = select.value !== "custom";
  });

  const days = checkbox("Statistiques par jour", true);
  const sessions = checkbox("Statistiques par session", true);
  const keys = checkbox("Statistiques par touche", false);
  const detail = checkbox(
    "Détail touche par touche — demande le déverrouillage, fichier non chiffré",
    false,
  );
  const warn = warning(id);
  detail.input.setAttribute("aria-controls", warn.box.id);
  detail.input.addEventListener("change", () => {
    warn.box.hidden = !detail.input.checked;
    warn.consent.checked = false;
  });
  const checks = el("div", "settings-checks");
  checks.append(days.row, sessions.row, keys.row, detail.row, warn.box);

  const status = statusLine();
  const run = button("Exporter en CSV", true, start);
  const actions = el("div", "settings-actions");
  actions.append(run);
  section.append(period, range, checks, actions, status.node);

  /** Marque le champ de date fautif, ou aucun. */
  function markDates(bad) {
    for (const input of [from.input, to.input])
      input.setAttribute("aria-invalid", String(input === bad));
  }
  for (const f of [from, to])
    f.input.addEventListener("input", () => markDates(null));

  /** Corps de la demande, ou un message quand le choix ne peut pas partir. */
  function request() {
    const body = {
      filters: select.value === "filters" ? ctx.query.slice(1) : "period=all",
      days: days.input.checked,
      sessions: sessions.input.checked,
      keys: keys.input.checked,
      detail: detail.input.checked,
    };
    if (!body.days && !body.sessions && !body.keys && !body.detail)
      return texts.none;
    if (body.detail && !warn.consent.checked) return texts.consent;
    if (select.value !== "custom") return body;
    const max = isoDay(new Date());
    const [a, b] = [from.input.value, to.input.value];
    const bad =
      !a || a > max ? from.input : !b || b > max || a > b ? to.input : null;
    markDates(bad);
    if (bad) return texts.dates;
    return { ...body, from: a, to: b };
  }

  async function start() {
    const body = request();
    if (typeof body === "string") {
      status.show(body, true);
      if (body === texts.dates)
        range.querySelector("[aria-invalid=true]").focus();
      if (body === texts.consent) warn.consent.focus();
      return;
    }
    // L'état connu de la clé évite d'ouvrir la fenêtre de Windows pour rien ; le serveur vérifie de toute façon.
    if (body.detail && ctx.key && !ctx.key.unlocked) return locked();
    run.disabled = true;
    status.show(texts.picking);
    let result;
    try {
      result = await postJson("/api/export", body);
    } catch (error) {
      result = { error };
    }
    run.disabled = false;
    if (result.outcome === "locked") return locked();
    // Chaque export du détail demande un nouvel accord.
    if (result.outcome === "done") warn.consent.checked = false;
    const [text, bad] = describe(result);
    status.show(text, bad);
    if (!section.contains(document.activeElement)) run.focus();
  }

  function locked() {
    status.show(texts.locked, true);
    // Verrouillé depuis le rendu : l'en-tête est relu, puis le dialogue s'ouvre.
    ctx.refreshKey().then(() => ctx.unlock());
  }

  return section;
}

/** Blocs du brut illisibles, absents du détail touche par touche. */
function lost(n) {
  if (!n) return "";
  return n === 1
    ? " Un bloc du brut n'a pas pu être déchiffré : il manque au détail touche par touche."
    : ` ${n} blocs du brut n'ont pas pu être déchiffrés : ils manquent au détail touche par touche.`;
}

/** Échec dont le détail touche par touche, en clair, n'a pas pu être supprimé : la page le nomme. */
const left = ({ folder, files }) =>
  `L'export a échoué, et le fichier ${files.join(", ")} n'a pas pu être supprimé de ${folder}. Il contient en clair une partie des touches tapées sur la période : supprimez-le vous-même.`;

/** Texte de la ligne d'état après la réponse de /api/export, et s'il signale un problème. */
export function describe(result) {
  if (result.error) return [failure(result.error), true];
  if (result.outcome === "cancelled") return [""];
  if (result.outcome === "invalid") return [texts.invalid, true];
  if (result.outcome === "failed" && result.files?.length && result.folder)
    return [left(result), true];
  if (result.outcome !== "done") return [texts.failed, true];
  const n = result.files.length;
  return [
    `${n === 1 ? "Fichier écrit" : `${n} fichiers écrits`} dans ${result.folder} : ${result.files.join(", ")}.${lost(result.unreadable)}`,
  ];
}
