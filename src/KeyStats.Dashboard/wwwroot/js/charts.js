// ECharts, servi depuis vendor/ (aucun CDN). Le fichier n'est chargé qu'à la première vue qui trace un graphique.

import { nf } from "./format.js";

let loading = null;

/** Renvoie l'objet echarts, après avoir chargé le script une seule fois. */
export function loadCharts() {
  if (window.echarts) return Promise.resolve(window.echarts);
  loading ??= new Promise((resolve, reject) => {
    const script = document.createElement("script");
    script.src = "vendor/echarts/echarts.min.js";
    const fail = () => {
      loading = null;
      script.remove();
      reject(
        new Error("vendor/echarts/echarts.min.js : chargement impossible"),
      );
    };
    // Un fichier chargé qui ne définit pas echarts compte comme un échec, sans rester en cache.
    script.onload = () => (window.echarts ? resolve(window.echarts) : fail());
    script.onerror = fail;
    document.head.append(script);
  });
  return loading;
}

/** Valeur d'une variable CSS de :root, pour que les graphiques suivent les jetons. */
export const token = (name) =>
  getComputedStyle(document.documentElement).getPropertyValue(name).trim();

export const reducedMotion = () =>
  matchMedia("(prefers-reduced-motion: reduce)").matches;

/** Étiquette d'un repère d'axe, sombre comme l'infobulle. */
export function pointerLabel(extra) {
  return {
    backgroundColor: token("--text"),
    color: token("--on-primary"),
    fontSize: 11,
    padding: [3, 6],
    borderRadius: 4,
    ...extra,
  };
}

/** Repère en croix : les lignes suivent le pointeur, seule l'étiquette des axes de valeurs s'affiche. */
export function crossPointer() {
  return {
    type: "cross",
    lineStyle: { color: token("--border-strong"), type: "dashed" },
    crossStyle: { color: token("--border-strong"), type: "dashed" },
    label: pointerLabel({ show: false }),
  };
}

/**
 * Réglages communs : animation, police, marges et infobulle sombre de la maquette. L'infobulle suit
 * l'axe horizontal : elle s'ouvre dès que le pointeur est dans le graphique, sans viser la courbe, et
 * l'axe vertical porte la valeur à hauteur du pointeur. Un nuage de points la remplace par
 * scatterTooltip.
 */
export function baseOption() {
  return {
    // Assez longue pour être vue : les courbes se tracent, les barres montent, et un changement de
    // filtre fait glisser les séries vers leurs nouvelles valeurs (drawKept), au rythme des chiffres
    // clés (count-up.js). Aucune sous reduced-motion.
    animation: !reducedMotion(),
    animationDuration: 800,
    animationEasing: "cubicOut",
    animationDurationUpdate: 700,
    animationEasingUpdate: "cubicOut",
    textStyle: { fontFamily: token("--font") },
    grid: { left: 8, right: 16, top: 32, bottom: 8, containLabel: true },
    tooltip: {
      trigger: "axis",
      axisPointer: crossPointer(),
      confine: true,
      backgroundColor: token("--text"),
      borderWidth: 0,
      textStyle: { color: token("--on-primary"), fontSize: 12 },
    },
  };
}

/** Valeur d'un repère : au dixième, sauf si l'axe écrit ses graduations lui-même. */
const pointerValue = (v) => nf.format(Math.round(v * 10) / 10);

/**
 * Nuage de points : l'infobulle reste celle du point survolé, l'axe horizontal n'ayant pas de valeur
 * unique à lire ; les deux axes portent quand même un repère qui suit le pointeur.
 */
export function scatterTooltip(base) {
  const { axisPointer: _, ...tooltip } = base.tooltip;
  return { ...tooltip, trigger: "item" };
}

/** Repère d'un axe de nuage : affiché seul, l'infobulle ne suivant pas l'axe. */
export const scatterPointer = {
  show: true,
  triggerTooltip: false,
  type: "line",
  lineStyle: { type: "dashed" },
};

/**
 * Axe de valeurs gradué en français ; extra le complète ou le remplace. Son repère affiche la valeur
 * à hauteur du pointeur, écrite comme les graduations.
 */
export function valueAxis(extra) {
  const muted = token("--muted");
  // Un gabarit ECharts en chaîne (« {value} % ») ne s'applique pas à l'étiquette : valeur au dixième.
  const own = extra?.axisLabel?.formatter;
  const tick = typeof own === "function" ? own : pointerValue;
  return {
    type: "value",
    nameTextStyle: { color: muted, fontSize: 12, align: "left" },
    splitLine: { lineStyle: { color: token("--border") } },
    axisLine: { lineStyle: { color: token("--border-strong") } },
    ...extra,
    axisPointer: {
      ...extra?.axisPointer,
      label: pointerLabel({
        show: true,
        formatter: ({ value }) => tick(value),
        ...extra?.axisPointer?.label,
      }),
    },
    axisLabel: {
      color: muted,
      fontSize: 12,
      formatter: (v) => nf.format(v),
      ...extra?.axisLabel,
    },
  };
}

/** Trace dans node et suit sa taille ; l'ancien graphique de la vue est libéré. */
export function mount(echarts, node, option) {
  const chart = echarts.init(node, null, { renderer: "svg" });
  chart.setOption(option);
  const observer = new ResizeObserver(() => {
    if (!node.isConnected) {
      observer.disconnect();
      chart.dispose();
    } else chart.resize();
  });
  observer.observe(node);
  return chart;
}

/** Graphiques des cartes, gardés d'un rendu à l'autre : { key, chart, node, observer }. */
const kept = new Set();

/** Attributs de la nouvelle zone repris par l'ancienne : description, rôle et classe. */
const ADOPTED = ["class", "role", "aria-label", "aria-describedby"];

/**
 * Trace option dans node, sous key. Un graphique du rendu précédent sous la même clé, sorti de la
 * page, est repris : son nœud remplace node et ses séries passent des anciennes valeurs aux nouvelles
 * au lieu d'être retracées. Renvoie le nœud du graphique.
 */
export function drawKept(echarts, key, node, option) {
  const old = [...kept].find((k) => k.key === key && !k.node.isConnected);
  if (old) {
    for (const name of ADOPTED) {
      const value = node.getAttribute(name);
      if (value === null) old.node.removeAttribute(name);
      else old.node.setAttribute(name, value);
    }
    node.replaceWith(old.node);
    old.chart.resize();
    // Sans fusion : une propriété absente de la nouvelle option ne survit pas, les séries glissent quand même.
    old.chart.setOption(option, { notMerge: true });
    return old.node;
  }
  const chart = echarts.init(node, null, { renderer: "svg" });
  chart.setOption(option);
  const observer = new ResizeObserver(() => {
    if (node.isConnected) chart.resize();
  });
  observer.observe(node);
  kept.add({ key, chart, node, observer });
  return node;
}

/** Libère les graphiques gardés qui ne sont plus dans la page et qu'aucun rendu n'a repris. */
export function releaseDetached() {
  for (const k of kept) {
    if (k.node.isConnected) continue;
    k.observer.disconnect();
    k.chart.dispose();
    kept.delete(k);
  }
}
