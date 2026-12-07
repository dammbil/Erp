import { useEffect, useState } from "react";
import { api } from "./api";

export type Apparence = {
  nomApplication: string; theme?: string; sousTitre?: string | null; titreOnglet?: string | null; iconeBase64?: string | null; iconeDansMenu: boolean; couleurMenu: string;
  connexionTitre?: string | null; connexionMessage?: string | null; connexionCouleur1: string; connexionCouleur2: string;
  connexionImageBase64?: string | null; connexionPosition: string;
  societe: { logo?: string | null; raisonSociale?: string | null; adresse?: string | null; telephone?: string | null; email?: string | null;
    siteWeb?: string | null; matriculeFiscal?: string | null; registreCommerce?: string | null };
};

export const COULEUR_MENU_DEFAUT = "#082420";
const DEFAUT: Apparence = {
  nomApplication: "ERP", sousTitre: "Facturation", iconeDansMenu: false, couleurMenu: COULEUR_MENU_DEFAUT,
  connexionCouleur1: "#0b2e28", connexionCouleur2: "#1a5a4d", connexionPosition: "Centre", societe: {},
};

let courante: Apparence = DEFAUT;
/** Aperçu non enregistré (page Apparence) : conservé si la page est remontée, par exemple au passage au thème « Bandeau ». */
let apercu: Partial<Apparence> | null = null;
export const apercuEnCours = () => apercu;
const abonnes = new Set<(a: Apparence) => void>();

export const titreOnglet = (a: Apparence) => a.titreOnglet?.trim() || [a.nomApplication, a.sousTitre].filter(Boolean).join(" — ");

/** Titre de l'onglet et icône (favicon) du navigateur. */
function appliquer(a: Apparence) {
  document.title = titreOnglet(a);
  document.documentElement.dataset.theme = a.theme || "classique";
  try { localStorage.setItem("erp-theme", a.theme || "classique"); } catch { /* stockage indisponible */ }
  let lien = document.querySelector<HTMLLinkElement>("link[rel~='icon']");
  if (a.iconeBase64) {
    if (!lien) { lien = document.createElement("link"); lien.rel = "icon"; document.head.appendChild(lien); }
    lien.href = a.iconeBase64;
  } else lien?.remove();
}

/** Charge (ou recharge après modification) l'apparence publique. */
export async function rafraichirApparence() {
  try {
    courante = { ...DEFAUT, ...(await api.get<Apparence>("/auth/apparence")) };
    apercu = null;
  } catch { /* hors ligne : apparence par défaut */ }
  appliquer(courante);
  abonnes.forEach((f) => f(courante));
  return courante;
}

/** Aperçu immédiat (page de paramétrage) sans enregistrer. */
export function apercuApparence(a: Partial<Apparence>) {
  apercu = { ...(apercu ?? {}), ...a };
  courante = { ...courante, ...a };
  appliquer(courante);
  abonnes.forEach((f) => f(courante));
}

let charge = false;
export function useApparence() {
  const [a, setA] = useState(courante);
  useEffect(() => {
    abonnes.add(setA);
    if (!charge) { charge = true; rafraichirApparence(); }
    return () => { abonnes.delete(setA); };
  }, []);
  return a;
}
