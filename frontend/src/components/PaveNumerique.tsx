import { useEffect, useState } from "react";

/*
 * Pavé numérique tactile du point de vente : il écrit dans le dernier champ touché (quantité, prix, remise, montant
 * d'un paiement, fond de caisse…). Le champ garde le focus pendant la frappe (les touches n'en prennent pas), et le
 * clavier de l'appareil ne s'ouvre pas sur les champs numériques (inputmode « none »).
 */

let cible: HTMLInputElement | null = null;
let tampon = "";
let nouveau = true;
const abonnes = new Set<() => void>();
const prevenir = () => abonnes.forEach((f) => f());

function estSaisissable(e: EventTarget | null): e is HTMLInputElement {
  return e instanceof HTMLInputElement && !e.disabled && !e.readOnly && (e.type === "number" || e.dataset.pave !== undefined);
}

let installe = false;
function installer() {
  if (installe) return;
  installe = true;
  document.addEventListener("focusin", (e) => {
    if (!estSaisissable(e.target)) return;
    if (cible !== e.target) { cible = e.target; tampon = e.target.value; nouveau = true; prevenir(); }
  });
}

/** Valeur écrite comme une frappe au clavier : React reçoit l'événement « input » et met son état à jour. */
function ecrire(v: string) {
  if (!cible || !document.body.contains(cible) || cible.disabled || cible.readOnly) return;
  tampon = v;
  // Un champ numérique refuse « 12. » ou « - » : on lui donne la partie valide, le tampon garde la saisie en cours
  const valeur = cible.type === "number" ? (/^-?\d*\.?\d*$/.test(v) ? v.replace(/\.$/, "").replace(/^-$/, "") : "") : v;
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!;
  setter.call(cible, valeur);
  cible.dispatchEvent(new Event("input", { bubbles: true }));
  prevenir();
}

function touche(k: string) {
  if (!cible || !document.body.contains(cible)) return;
  const etaitNouveau = nouveau;
  const base = etaitNouveau ? "" : tampon;
  nouveau = false;
  switch (k) {
    case "C": ecrire(""); break;
    case "⌫": ecrire((etaitNouveau ? cible.value : tampon).slice(0, -1)); break;
    case ".": ecrire(base.includes(".") ? base : (base || "0") + "."); break;
    case "±": ecrire(base.startsWith("-") ? base.slice(1) : "-" + base); break;
    case "OK": {
      const c = cible;
      c.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", bubbles: true }));
      c.blur();
      cible = null; tampon = ""; nouveau = true; prevenir();
      break;
    }
    default: ecrire(base === "0" ? k : base + k);
  }
}

/** Les champs numériques n'ouvrent plus le clavier de l'appareil tant qu'un pavé est affiché. */
function sansClavierSysteme() {
  const appliquer = () => document.querySelectorAll<HTMLInputElement>("input[type=number], input[data-pave]").forEach((i) => {
    if (i.getAttribute("inputmode") !== "none") i.setAttribute("inputmode", "none");
  });
  appliquer();
  const obs = new MutationObserver(appliquer);
  obs.observe(document.body, { childList: true, subtree: true });
  return () => {
    obs.disconnect();
    document.querySelectorAll<HTMLInputElement>("input[inputmode=none]").forEach((i) => i.removeAttribute("inputmode"));
  };
}

let montes = 0;

export default function PaveNumerique({ compact, raccourcis }: { compact?: boolean; raccourcis?: { libelle: string; action: () => void }[] }) {
  const [, rafraichir] = useState(0);
  useEffect(() => {
    installer();
    const f = () => rafraichir((n) => n + 1);
    abonnes.add(f);
    montes++;
    const fin = montes === 1 ? sansClavierSysteme() : null;
    // Champ déjà actif (autofocus d'une fenêtre ouverte en même temps que le pavé)
    const a = document.activeElement;
    if (estSaisissable(a) && a !== cible) { cible = a; tampon = a.value; nouveau = true; }
    f();
    return () => { abonnes.delete(f); montes--; fin?.(); };
  }, []);
  const actif = !!cible && document.body.contains(cible);
  const libelle = actif ? (cible!.dataset.pave || cible!.title || cible!.getAttribute("aria-label") || "") : "";
  const touches = ["7", "8", "9", "⌫", "4", "5", "6", "C", "1", "2", "3", "±", "0", "00", ".", "OK"];
  return (
    <div className={`pave${compact ? " compact" : ""}`} onPointerDown={(e) => e.preventDefault()} onMouseDown={(e) => e.preventDefault()}>
      <div className="pave-ecran">
        {actif ? <><small>{libelle}</small><b>{nouveau ? cible!.value || "0" : tampon || "0"}</b></> : <small>Touchez un champ (quantité, prix, remise, montant…) puis saisissez</small>}
      </div>
      {raccourcis && raccourcis.length > 0 && (
        <div className="pave-raccourcis">{raccourcis.map((r) => <button key={r.libelle} type="button" onClick={r.action}>{r.libelle}</button>)}</div>
      )}
      <div className="pave-touches">
        {touches.map((k) => (
          <button key={k} type="button" disabled={!actif} className={k === "OK" ? "ok" : k === "C" || k === "⌫" ? "efface" : ""} onClick={() => touche(k)}>{k}</button>
        ))}
      </div>
    </div>
  );
}
