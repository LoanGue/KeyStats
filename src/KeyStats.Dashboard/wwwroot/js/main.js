// Cadre du tableau de bord : routage par fragment (#/page?filtres), en-tête et état de l'agent.

import { initAgentStart, showAgentStart } from "./agent-start.js";
import { getJson } from "./api.js";
import { releaseDetached } from "./charts.js";
import { filterQuery, loadOptions, renderFilters } from "./filters.js";
import { defaultPage, pages } from "./pages.js";
import { parseRoute, routeParams } from "./route.js";
import { keyHeader } from "./key-state.js";
import { markRefreshing, playEntrance } from "./motion.js";
import { showNotice } from "./notice.js";
import { el, showError, showLoadingLater, showPending } from "./states.js";
import { openSetup } from "./setup.js";
import { initUnlock } from "./unlock.js";

const $ = (id) => document.getElementById(id);
const view = $("view");
let status = { setup: false, agentRunning: false };
let key = null;
let renderId = 0;
// Page affichée : un rendu de la même page (filtre, nouvel essai) estompe au lieu de rejouer l'entrée.
let shownPage = null;
// Après un déverrouillage ou un verrouillage, l'en-tête et la vue suivent la nouvelle clé.
const openUnlock = initUnlock(
  () => key,
  async () => {
    await refreshStatus();
    render();
  },
);

const parseHash = () =>
  parseRoute(location.hash, (id) => Object.hasOwn(pages, id), defaultPage);

function go(id, filters) {
  location.hash = `#/${id}${filterQuery(filters)}`;
}

async function refreshStatus() {
  const [s, k] = await Promise.allSettled([
    getJson("/api/status"),
    getJson("/api/key"),
  ]);
  status = s.status === "fulfilled" ? s.value : status;
  // Un échec de lecture rend l'état inconnu (null) : il n'est ni verrouillé ni déverrouillé.
  key = k.status === "fulfilled" ? k.value : null;
  $("agent-on").hidden = s.status !== "fulfilled" || !status.agentRunning;
  $("agent-off").hidden = s.status !== "fulfilled" || status.agentRunning;
  showAgentStart($("agent-start"), !$("agent-off").hidden);
  const shown = keyHeader(key);
  $("key-locked").hidden = !shown.locked;
  $("key-open").hidden = !shown.open;
  $("unlock-open").hidden = !shown.unlock;
  $("key-lock").hidden = !shown.lock;
  $("setup-open").hidden = !shown.setup;
  const note = $("key-note");
  note.hidden = !shown.note;
  if (shown.note) {
    note.title = shown.note.title;
    note.replaceChildren(
      shown.note.text,
      el("span", "sr-only", ` : ${shown.note.title}`),
    );
  }
  document.querySelector(".pill-sep").hidden = s.status !== "fulfilled";
}

function renderNav(id, filters) {
  for (const link of document.querySelectorAll(".nav a[data-page]")) {
    // Les liens de la navigation gardent les filtres choisis.
    link.href = `#/${link.dataset.page}${filterQuery(filters)}`;
    if (link.dataset.page === id) link.setAttribute("aria-current", "page");
    else link.removeAttribute("aria-current");
  }
}

async function render() {
  const current = ++renderId;
  // La liste des applications suit la période et le clavier de l'adresse ; sans elle, les filtres restent lisibles.
  await loadOptions(routeParams(location.hash)).catch(() => {});
  if (current !== renderId) return;
  const { id, filters } = parseHash();
  const page = pages[id];
  // Une valeur ignorée disparaît aussi de l'adresse, sans entrée d'historique.
  const canonical = `#/${id}${filterQuery(filters)}`;
  if (location.hash !== canonical) history.replaceState(null, "", canonical);
  renderNav(id, filters);
  document.title = `${page.title} · KeyStats`;
  $("page-title").textContent = page.title;
  $("page-description").textContent = page.description;
  $("filters").hidden = !page.filters;
  if (page.filters)
    renderFilters($("filters"), filters, (next) => go(id, next));
  if (!page.render) {
    // Un rendu précédent encore en cours ne retirera pas l'attribut : il n'est plus le plus récent.
    view.removeAttribute("aria-busy");
    showPending(view);
    playEntrance(view, true);
    shownPage = id;
    return;
  }
  const fresh = id !== shownPage;
  const ctx = {
    filters,
    query: filterQuery(filters),
    status,
    // Lu à chaque accès : refreshKey peut changer l'état après le rendu.
    get key() {
      return key;
    },
    setFilters: (next) => go(id, next),
    retry: render,
    unlock: openUnlock,
    // Relit l'état de la clé pour l'en-tête, sans redessiner la vue.
    refreshKey: refreshStatus,
    // Avis sous l'en-tête, pour une réponse arrivée après que sa carte a quitté la page.
    notify: (text) => showNotice($("app-notice"), text, $("page-title")),
    // Une vue plus récente a pu être demandée pendant le chargement.
    isCurrent: () => current === renderId,
  };
  // Une vue qui répond vite remplace directement la précédente, sans passer par le squelette.
  const cancelLoading = showLoadingLater(view, ctx.isCurrent);
  view.setAttribute("aria-busy", "true");
  if (!fresh) markRefreshing(view);
  try {
    await page.render(view, ctx);
  } catch (error) {
    if (ctx.isCurrent()) showError(view, error, render);
  } finally {
    cancelLoading();
    if (ctx.isCurrent()) {
      view.removeAttribute("aria-busy");
      // Graphiques de l'ancien contenu que ce rendu n'a pas repris.
      releaseDetached();
      playEntrance(view, fresh);
      shownPage = id;
    }
  }
}

/** L'assistant couvre la fenêtre jusqu'à ce que le chiffrement soit configuré. */
function setup() {
  openSetup(() => refreshStatus().then(render));
}

async function start() {
  await refreshStatus();
  window.addEventListener("hashchange", render);
  // L'agent peut être arrêté ou relancé pendant que la fenêtre est ouverte.
  // La vue affichée a reçu l'ancien état : elle est redessinée s'il a changé.
  const followAgent = async () => {
    const before = status.agentRunning;
    await refreshStatus();
    if (status.agentRunning !== before) render();
  };
  window.addEventListener("focus", followAgent);
  initAgentStart($("agent-start"), followAgent);
  $("setup-open").addEventListener("click", setup);
  // Premier lancement : l'assistant couvre la fenêtre jusqu'à ce que le chiffrement soit configuré.
  if (key && !key.setup) setup();
  else render();
}

start();
