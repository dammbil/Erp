/**
 * Traduction de l'interface (français → anglais / arabe).
 *
 * Le français est la langue source : chaque texte de l'interface est sa propre clé. Les dictionnaires
 * (i18n/en.json, i18n/ar.json) associent le texte français à sa traduction ; une clé peut contenir des
 * emplacements {0}, {1}… pour les textes composés (« Contrat {0} », messages d'erreur du serveur).
 *
 * La traduction s'applique au rendu (nœuds de texte et attributs placeholder / title / aria-label) par un
 * observateur du DOM, ce qui couvre tout l'ERP, impressions et messages du serveur compris, sans modifier
 * chaque composant. Les données saisies (noms, désignations…) ne sont pas traduites, sauf si elles
 * coïncident exactement avec un libellé de l'interface. Un élément marqué data-no-i18n n'est jamais traduit.
 */

export type Langue = "fr" | "en" | "ar";
export const LANGUES: { code: Langue; libelle: string }[] = [
  { code: "fr", libelle: "Français" },
  { code: "en", libelle: "English" },
  { code: "ar", libelle: "العربية" },
];

const CLE = "erp.langue";
function lire(): Langue {
  try {
    // ?langue=en dans l'adresse : choix mémorisé (liens directs, tests)
    const q = new URLSearchParams(window.location.search).get("langue");
    if (q === "en" || q === "ar" || q === "fr") localStorage.setItem(CLE, q);
    const v = localStorage.getItem(CLE);
    if (v === "en" || v === "ar" || v === "fr") return v;
  } catch { /* stockage indisponible */ }
  return "fr";
}
export const langue: Langue = lire();
export const rtl = langue === "ar";
/** Locale des nombres et dates (chiffres latins en arabe, usage tunisien). */
export const locale = langue === "en" ? "en-GB" : langue === "ar" ? "ar-TN-u-nu-latn" : "fr-FR";

export function changerLangue(l: Langue) {
  try { localStorage.setItem(CLE, l); } catch { /* ignoré */ }
  window.location.reload();
}

type Dico = Record<string, string>;
/** Dictionnaire de la langue choisie, chargé à la demande (le français n'en télécharge aucun). */
let dico: Dico | null = null;

// Normalisation des clés : espaces multiples, espaces insécables.
const norm = (s: string) => s.replace(/[\s  ]+/g, " ").trim();
const exact = new Map<string, string>();
const motifs: { re: RegExp; cible: string; ordre: number[] }[] = [];

/** Charge le dictionnaire de la langue de l'interface (avant le premier rendu) ; sans effet en français. */
export async function chargerTraductions(): Promise<void> {
  if (langue === "fr" || dico) return;
  try {
    const m = langue === "en" ? await import("./i18n/en.json") : await import("./i18n/ar.json");
    dico = m.default as Dico;
  } catch { return; }     // dictionnaire indisponible : interface en français
  indexer(dico);
}

function indexer(d: Dico) {
  for (const [k, v] of Object.entries(d)) {
    if (!v) continue;
    const n = norm(k);
    if (/\{\d\}/.test(n)) {
      const ordre: number[] = [];
      const src = n.split(/(\{\d\})/).map((p) => {
        const m = p.match(/^\{(\d)\}$/);
        if (m) { ordre.push(Number(m[1])); return "(.+?)"; }
        return p.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
      }).join("");
      motifs.push({ re: new RegExp(`^${src}$`, "s"), cible: v, ordre });
    } else exact.set(n, v);
  }
  // Les motifs les plus spécifiques (plus de texte fixe) d'abord
  motifs.sort((a, b) => b.re.source.replace(/\(\.\+\?\)/g, "").length - a.re.source.replace(/\(\.\+\?\)/g, "").length);
}

const cache = new Map<string, string>();

/** Traduit un texte de l'interface (renvoie le texte tel quel s'il est inconnu). */
export function t(texte: string): string {
  if (!dico || !texte) return texte;
  const n = norm(texte);
  if (!n || !/[A-Za-zÀ-ÿ]/.test(n)) return texte;
  const c = cache.get(n);
  if (c !== undefined) return c === n ? texte : garderEspaces(texte, c);
  const r = traduire(n, 0);
  cache.set(n, r);
  return r === n ? texte : garderEspaces(texte, r);
}

function garderEspaces(orig: string, trad: string) {
  const deb = orig.match(/^\s*/)![0], fin = orig.match(/\s*$/)![0];
  return deb + trad + fin;
}

function traduire(n: string, profondeur: number): string {
  const e = exact.get(n);
  if (e !== undefined) return e;
  // « Libellé : » / « Libellé * » / « (Libellé) »
  const ponct = n.match(/^(.*?)(\s*[:*?!.…]+)$/);
  if (ponct && exact.has(ponct[1])) return exact.get(ponct[1]) + ponct[2];
  for (const m of motifs) {
    const r = m.re.exec(n);
    if (r) {
      let s = m.cible;
      m.ordre.forEach((i, j) => { s = s.replace(`{${i}}`, profondeur < 2 ? traduire(r[j + 1], profondeur + 1) : r[j + 1]); });
      return s;
    }
  }
  // Textes composés : « A — B », « A · B », « A / B »
  if (profondeur < 2) {
    for (const sep of [" — ", " · ", " › ", " / ", " : "]) {
      if (n.includes(sep)) {
        const parts = n.split(sep);
        const tr = parts.map((p) => traduire(p, profondeur + 1));
        if (tr.some((x, i) => x !== parts[i])) return tr.join(sep);
      }
    }
  }
  return n;
}

// ---------------------------------------------------------------- Traduction du DOM

const ATTRIBUTS = ["placeholder", "title", "aria-label", "alt"];
const posees = new WeakMap<Node, string>();          // dernière valeur traduite écrite par nous
const attrPosees = new WeakMap<Element, Map<string, string>>();

function exclu(el: Element | null): boolean {
  for (let e = el; e; e = e.parentElement) {
    if (e.hasAttribute?.("data-no-i18n") || e.tagName === "SCRIPT" || e.tagName === "STYLE" || e.tagName === "CODE"
      || e.tagName === "TEXTAREA" || (e as HTMLElement).isContentEditable) return true;
  }
  return false;
}

function texteNoeud(n: Text) {
  const v = n.nodeValue ?? "";
  if (posees.get(n) === v) return;
  if (exclu(n.parentElement)) return;
  const tr = t(v);
  if (tr !== v) { posees.set(n, tr); n.nodeValue = tr; }
}

function attributs(el: Element) {
  for (const a of ATTRIBUTS) {
    const v = el.getAttribute(a);
    if (!v) continue;
    const m = attrPosees.get(el);
    if (m?.get(a) === v) continue;
    const tr = t(v);
    if (tr !== v) {
      (attrPosees.get(el) ?? attrPosees.set(el, new Map()).get(el)!).set(a, tr);
      el.setAttribute(a, tr);
    }
  }
}

function parcourir(racine: Node) {
  if (racine.nodeType === Node.TEXT_NODE) { texteNoeud(racine as Text); return; }
  if (racine.nodeType !== Node.ELEMENT_NODE && racine.nodeType !== Node.DOCUMENT_FRAGMENT_NODE) return;
  if (racine.nodeType === Node.ELEMENT_NODE) {
    if (exclu(racine as Element)) return;
    attributs(racine as Element);
  }
  const w = document.createTreeWalker(racine, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
  for (let n = w.nextNode(); n; n = w.nextNode()) {
    if (n.nodeType === Node.TEXT_NODE) texteNoeud(n as Text);
    else attributs(n as Element);
  }
}

/** Démarre la traduction automatique (à appeler une fois, avant le rendu). */
export function demarrerTraduction() {
  const html = document.documentElement;
  html.lang = langue;
  html.dir = rtl ? "rtl" : "ltr";
  if (!dico) return;

  // Boîtes de dialogue natives
  const conf = window.confirm.bind(window), pro = window.prompt.bind(window), al = window.alert.bind(window);
  window.confirm = (m?: string) => conf(m ? t(m) : m);
  window.prompt = (m?: string, d?: string) => pro(m ? t(m) : m, d);
  window.alert = (m?: string) => al(m ? t(m) : m);

  // Titre de l'onglet
  const titre = document.querySelector("title");
  const majTitre = () => { const tr = t(document.title); if (tr !== document.title) document.title = tr; };

  const obs = new MutationObserver((muts) => {
    for (const m of muts) {
      if (m.type === "characterData") texteNoeud(m.target as Text);
      else if (m.type === "attributes") { if (m.target.nodeType === Node.ELEMENT_NODE && !exclu(m.target as Element)) attributs(m.target as Element); }
      else m.addedNodes.forEach(parcourir);
    }
  });
  const go = () => {
    parcourir(document.body);
    obs.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATTRIBUTS });
    if (titre) new MutationObserver(majTitre).observe(titre, { childList: true, characterData: true, subtree: true });
    majTitre();
  };
  if (document.body) go(); else document.addEventListener("DOMContentLoaded", go);
}
