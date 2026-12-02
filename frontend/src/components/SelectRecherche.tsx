import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { t } from "../i18n";

/**
 * Autocomplétion de toutes les listes déroulantes de l'application.
 *
 * Installé une fois à la racine : toute <select> simple (ni multiple, ni avec `size`, ni marquée `data-natif`)
 * s'ouvre sur une liste avec champ de recherche au lieu du menu natif. La recherche ignore la casse et les accents et
 * accepte plusieurs mots dans n'importe quel ordre ; les groupes (optgroup) sont conservés. Le choix est appliqué à la
 * <select> d'origine (valeur + évènement « change »), si bien que les formulaires existants fonctionnent sans modification.
 *
 * Clavier : une lettre, Entrée, Espace, Alt+↓ ou F4 sur une liste ouvre la recherche (la lettre tapée la pré-remplit) ;
 * ↑ ↓ Page↑ Page↓ pour se déplacer, Entrée pour choisir, Échap ou Tab pour fermer.
 */

type Choix = { valeur: string; texte: string; groupe: string | null; desactive: boolean; cle: string };

const norm = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();

function eligible(el: EventTarget | null): el is HTMLSelectElement {
  return el instanceof HTMLSelectElement && !el.multiple && el.size <= 1 && !el.disabled && !el.hasAttribute("data-natif") && !el.closest("[data-natif]");
}

function lireOptions(s: HTMLSelectElement): Choix[] {
  return Array.from(s.options).map((o) => ({
    valeur: o.value, texte: o.text.trim() || " ", groupe: o.parentElement instanceof HTMLOptGroupElement ? o.parentElement.label : null,
    desactive: o.disabled || (o.parentElement instanceof HTMLOptGroupElement && o.parentElement.disabled), cle: norm(`${o.text} ${o.value}`),
  }));
}

/** Applique la valeur à la <select> comme le ferait l'utilisateur (React écoute l'évènement « change »). */
function appliquer(s: HTMLSelectElement, valeur: string) {
  if (s.value !== valeur) {
    s.value = valeur;
    s.dispatchEvent(new Event("input", { bubbles: true }));
    s.dispatchEvent(new Event("change", { bubbles: true }));
  }
}

export default function SelectRecherche() {
  const [cible, setCible] = useState<HTMLSelectElement | null>(null);
  const [q, setQ] = useState("");
  const [actif, setActif] = useState(0);
  const [pos, setPos] = useState<{ left: number; top: number; width: number; haut: boolean; maxH: number } | null>(null);
  const [options, setOptions] = useState<Choix[]>([]);
  const champ = useRef<HTMLInputElement>(null);
  const liste = useRef<HTMLDivElement>(null);
  const boite = useRef<HTMLDivElement>(null);
  const ouverte = useRef<HTMLSelectElement | null>(null);
  useEffect(() => { ouverte.current = cible; }, [cible]);

  const fermer = useCallback((rendreFocus = true) => {
    setCible((c) => { if (c && rendreFocus) c.focus({ preventScroll: true }); return null; });
  }, []);

  const ouvrir = useCallback((s: HTMLSelectElement, saisie = "") => {
    const opts = lireOptions(s);
    setOptions(opts);
    setQ(saisie);
    const i = saisie ? 0 : Math.max(0, opts.findIndex((o) => o.valeur === s.value && !o.desactive));
    setActif(i);
    setCible(s);
  }, []);

  // Interception des listes natives (souris, tactile, clavier)
  useEffect(() => {
    const pointeur = (e: Event) => {
      const s = e.target instanceof HTMLOptionElement ? e.target.parentElement : e.target;
      if (!eligible(s)) return;
      if (e instanceof MouseEvent && e.button !== 0) return;
      e.preventDefault();
      s.focus({ preventScroll: true });
      if (ouverte.current === s) setCible(null); else ouvrir(s);
    };
    const clavier = (e: KeyboardEvent) => {
      const s = e.target;
      if (!eligible(s) || e.ctrlKey || e.metaKey) return;
      const lettre = e.key.length === 1 && !e.altKey && e.key !== " ";
      if (lettre || e.key === "Enter" || e.key === " " || e.key === "F4" || (e.altKey && (e.key === "ArrowDown" || e.key === "ArrowUp"))) {
        e.preventDefault();
        ouvrir(s, lettre ? e.key : "");
      }
    };
    document.addEventListener("mousedown", pointeur, true);
    document.addEventListener("touchstart", pointeur, { capture: true, passive: false });
    document.addEventListener("keydown", clavier, true);
    return () => {
      document.removeEventListener("mousedown", pointeur, true);
      document.removeEventListener("touchstart", pointeur, true);
      document.removeEventListener("keydown", clavier, true);
    };
  }, [ouvrir]);

  // Position sous la liste (ou au-dessus s'il manque de place), suivie au défilement et au redimensionnement
  const placer = useCallback(() => {
    if (!cible) return;
    if (!cible.isConnected) { setCible(null); return; }
    const r = cible.getBoundingClientRect();
    const bas = window.innerHeight - r.bottom - 8, haut = r.top - 8;
    const versLeHaut = bas < 260 && haut > bas;
    const width = Math.min(Math.max(r.width, 260), window.innerWidth - 16);
    const left = Math.min(Math.max(8, document.dir === "rtl" ? r.right - width : r.left), window.innerWidth - width - 8);
    setPos({ left, top: versLeHaut ? r.top - 4 : r.bottom + 4, width, haut: versLeHaut, maxH: Math.min(360, Math.max(160, versLeHaut ? haut : bas)) });
  }, [cible]);

  useLayoutEffect(() => {
    if (!cible) { setPos(null); return; }
    placer();
    const fermerDehors = (e: Event) => {
      const n = e.target as Node;
      if (boite.current?.contains(n) || n === cible) return;
      setCible(null);
    };
    const defil = (e: Event) => { if (!boite.current?.contains(e.target as Node)) placer(); };
    document.addEventListener("mousedown", fermerDehors, true);
    document.addEventListener("touchstart", fermerDehors, true);
    window.addEventListener("scroll", defil, true);
    window.addEventListener("resize", placer);
    return () => {
      document.removeEventListener("mousedown", fermerDehors, true);
      document.removeEventListener("touchstart", fermerDehors, true);
      window.removeEventListener("scroll", defil, true);
      window.removeEventListener("resize", placer);
    };
  }, [cible, placer]);

  // Le champ de recherche prend le focus dès qu'il est affiché (la frappe y continue)
  const affiche = pos !== null;
  useLayoutEffect(() => { if (cible && affiche) champ.current?.focus({ preventScroll: true }); }, [cible, affiche]);

  const filtrees = useMemo(() => {
    const mots = norm(q).split(/\s+/).filter(Boolean);
    if (mots.length === 0) return options;
    return options.filter((o) => mots.every((m) => o.cle.includes(m) || (o.groupe != null && norm(o.groupe).includes(m))));
  }, [options, q]);

  useEffect(() => { setActif((i) => Math.min(i, Math.max(0, filtrees.length - 1))); }, [filtrees.length]);

  // L'option active reste visible
  useEffect(() => {
    liste.current?.querySelector<HTMLElement>(`[data-i="${actif}"]`)?.scrollIntoView({ block: "nearest" });
  }, [actif, cible]);

  if (!cible || !pos) return null;

  const choisir = (o: Choix | undefined) => {
    if (!o || o.desactive) return;
    appliquer(cible, o.valeur);
    fermer();
  };
  const deplacer = (pas: number) => {
    if (filtrees.length === 0) return;
    const sens = pas > 0 ? 1 : -1;
    let i = Math.min(Math.max(actif + pas, 0), filtrees.length - 1);
    while (filtrees[i]?.desactive && i + sens >= 0 && i + sens < filtrees.length) i += sens;
    if (!filtrees[i]?.desactive) setActif(i);
  };
  const touche = (e: React.KeyboardEvent) => {
    switch (e.key) {
      case "ArrowDown": e.preventDefault(); deplacer(1); break;
      case "ArrowUp": e.preventDefault(); deplacer(-1); break;
      case "PageDown": e.preventDefault(); deplacer(8); break;
      case "PageUp": e.preventDefault(); deplacer(-8); break;
      case "Home": if (!q) { e.preventDefault(); setActif(0); } break;
      case "End": if (!q) { e.preventDefault(); setActif(filtrees.length - 1); } break;
      case "Enter": e.preventDefault(); choisir(filtrees[actif]); break;
      case "Escape": e.preventDefault(); e.stopPropagation(); fermer(); break;
      case "Tab": fermer(); break;
    }
  };

  let groupe: string | null = null;
  const lignes: React.ReactNode[] = [];
  filtrees.forEach((o, i) => {
    if (o.groupe !== groupe) {
      groupe = o.groupe;
      if (groupe) lignes.push(<div key={`g${i}`} className="sr-groupe">{groupe}</div>);
    }
    lignes.push(
      <div key={`${i}-${o.valeur}`} data-i={i} role="option" aria-selected={o.valeur === cible.value} aria-disabled={o.desactive}
        className={`sr-option${i === actif ? " actif" : ""}${o.valeur === cible.value ? " choisi" : ""}${o.desactive ? " desactive" : ""}${o.valeur === "" ? " vide" : ""}`}
        onMouseMove={() => { if (i !== actif && !o.desactive) setActif(i); }}
        onMouseDown={(e) => { e.preventDefault(); choisir(o); }}>
        {surligner(o.texte, q)}
      </div>,
    );
  });

  return createPortal(
    <div ref={boite} className={`select-recherche${pos.haut ? " haut" : ""}`} role="dialog"
      style={{ left: pos.left, width: pos.width, ...(pos.haut ? { bottom: window.innerHeight - pos.top } : { top: pos.top }) }}>
      <input ref={champ} className="sr-champ" value={q} placeholder={t("Rechercher…")} aria-label={t("Rechercher…")} autoComplete="off" spellCheck={false}
        onChange={(e) => { setQ(e.target.value); setActif(0); }} onKeyDown={touche} />
      <div ref={liste} className="sr-liste" role="listbox" style={{ maxHeight: pos.maxH }}>
        {lignes.length ? lignes : <div className="sr-aucun">{t("Aucun résultat")}</div>}
      </div>
      {options.length > 12 && <div className="sr-pied">{filtrees.length} / {options.length}</div>}
    </div>,
    document.body,
  );
}

/** Met en évidence les mots recherchés dans le libellé (sans tenir compte des accents). */
function surligner(texte: string, q: string): React.ReactNode {
  const mots = norm(q).split(/\s+/).filter(Boolean);
  if (mots.length === 0) return texte;
  const n = norm(texte);
  if (n.length !== texte.length) return texte;
  const marques = new Array<boolean>(texte.length).fill(false);
  for (const m of mots) { let i = n.indexOf(m); while (i >= 0) { marques.fill(true, i, i + m.length); i = n.indexOf(m, i + m.length); } }
  const parts: React.ReactNode[] = [];
  let debut = 0;
  for (let i = 1; i <= texte.length; i++) {
    if (i === texte.length || marques[i] !== marques[debut]) {
      const s = texte.slice(debut, i);
      parts.push(marques[debut] ? <mark key={debut}>{s}</mark> : s);
      debut = i;
    }
  }
  return parts;
}
