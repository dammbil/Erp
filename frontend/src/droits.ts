/** Droits par module : correspondance écran → module et règles d'affichage des boutons. */
export type DroitsModule = { lire: boolean; creer: boolean; modifier: boolean; supprimer: boolean };
export type Droits = Record<string, DroitsModule>;

/** Module d'un écran (préfixe d'adresse le plus long qui correspond). */
const ROUTES: [string, string][] = [
  ["/assistant", "assistant"], ["/comptabilite", "comptabilite"], ["/analytique/configuration", "analytique-parametrage"], ["/analytique", "analytique"],
  ["/btp/terrain", "btp-terrain"], ["/btp", "btp"], ["/gmao/demandes", "gmao-demandes"], ["/immobilisations", "immobilisations"], ["/parc/reservations", "parc-reservations"], ["/parc", "parc"], ["/gmao", "gmao"],
  ["/restauration/cuisine", "restauration-cuisine"], ["/restauration", "restauration"],
  ["/documents/devis", "devis"], ["/documents/commandes", "commandes-clients"], ["/documents/factures", "factures"], ["/documents/avoirs", "factures"],
  ["/reglements", "reglements"], ["/traites", "reglements"], ["/efactures", "efacture"], ["/jofotara", "jofotara"],
  ["/articles", "articles"], ["/stock/familles", "articles"], ["/stock/attributs", "articles"],
  ["/stock/bons/voir", ""], ["/stock/bons/modifier", ""],
  ["/stock/bons/livraisons", "livraisons"], ["/stock/bons/retours", "livraisons"], ["/stock/bons/location-", "location"],
  ["/stock/bons/transferts", "stock"], ["/stock/bons/corrections", "stock"], ["/stock", "stock"],
  ["/stock/inventaires", "inventaires"], ["/stock/demandes", "demandes-transfert"], ["/stock/depots", "depots"],
  ["/achats/demandes", "commandes-fournisseurs"], ["/achats/commandes", "commandes-fournisseurs"], ["/achats/proposition", "commandes-fournisseurs"], ["/achats/receptions", "receptions"],
  ["/achats/factures", "factures-fournisseurs"], ["/achats/avoirs", "factures-fournisseurs"], ["/achats/a-facturer", "factures-fournisseurs"],
  ["/achats/paiements", "paiements-fournisseurs"], ["/achats/certificats", "paiements-fournisseurs"], ["/achats/declaration-retenues", "paiements-fournisseurs"],
  ["/achats/dettes", "paiements-fournisseurs"], ["/achats/tej", "tej"],
  ["/achats/charges", "factures-fournisseurs"], ["/achats/analyse-charges", "factures-fournisseurs"],
  ["/achats/echeancier", "paiements-fournisseurs"], ["/achats/releve", "paiements-fournisseurs"],
  ["/locations", "location"], ["/contrats", "contrats"], ["/communication", "communication"], ["/caisse", "caisse"], ["/tresorerie/ordres-paiement", "ordres-paiement"], ["/fabrication", "fabrication"], ["/rh", "rh"], ["/rh/presence", "rh-presence"], ["/rh/heures-sup", "rh-presence"], ["/rh/conges", "rh-conges"], ["/paie", "rh-paie"], ["/banque", "banque"], ["/pos", "pos"], ["/bordereaux/cheques", "bordereaux-cheques"], ["/bordereaux/traites", "bordereaux-traites"], ["/marges", "marges"], ["/tiers", "tiers"],
  ["/parametrage", "parametrage"], ["/utilisateurs", "utilisateurs"], ["/profils", "utilisateurs"], ["/reprise", "reprise"], ["/parametrage/migration", "reprise"],
];

export function moduleDeRoute(chemin: string): string | null {
  const p = chemin.split("?")[0];
  if (p === "/") return "tableau-de-bord";
  let res: [string, string] | null = null;
  for (const r of ROUTES) if ((p === r[0] || p.startsWith(r[0])) && (!res || r[0].length > res[0].length)) res = r;
  return res?.[1] || null;
}

/**
 * Feuille de style masquant les boutons non autorisés :
 * .d-creer / .d-modifier / .d-supprimer → module de l'écran courant ; .dm-<module>-<action> → module explicite.
 */
export function styleDroits(droits: Droits | undefined, moduleCourant: string | null): string {
  if (!droits) return "";
  const regles: string[] = [];
  for (const [m, d] of Object.entries(droits))
    for (const a of ["lire", "creer", "modifier", "supprimer"] as const) if (!d[a]) regles.push(`.dm-${m}-${a}`);
  const c = moduleCourant ? droits[moduleCourant] : undefined;
  if (c) for (const a of ["creer", "modifier", "supprimer"] as const) if (!c[a]) regles.push(`.d-${a}`);
  return regles.length ? `${regles.join(",")}{display:none!important}` : "";
}
