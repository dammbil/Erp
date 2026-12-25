import { locale } from "./i18n";
export const money = (v: number | null | undefined, d = 3) =>
  (v ?? 0).toLocaleString(locale, { minimumFractionDigits: d, maximumFractionDigits: d });

export const date = (v?: string | null) => (v ? new Date(v + (v.length === 10 ? "T00:00:00" : "")).toLocaleDateString(locale) : "");

/** Date locale AAAA-MM-JJ (toISOString donnerait la veille en Jordanie, UTC+3, entre minuit et 3 h). */
export const isoLocal = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
export const today = () => isoLocal(new Date());

export const addDays = (iso: string, n: number) => {
  const d = new Date(iso + "T00:00:00");
  d.setDate(d.getDate() + n);
  return isoLocal(d);
};

export const r3 = (v: number) => Math.round((v + Number.EPSILON) * 1000) / 1000;

export const SLUG_TYPE: Record<string, string> = { devis: "Devis", commandes: "Commande", factures: "Facture", avoirs: "Avoir" };
export const TYPE_SLUG: Record<string, string> = { Devis: "devis", Commande: "commandes", Facture: "factures", Avoir: "avoirs" };
export const TYPES_DOC: Record<string, string> = { Devis: "Devis", Commande: "Bon de commande", Facture: "Facture", Avoir: "Avoir" };

export const STATUTS_DOC: Record<string, string> = {
  Brouillon: "Brouillon", Valide: "Validé", PayePartiel: "Payé partiellement", Paye: "Payé",
  Annule: "Annulé", Transforme: "Transformé", PartiellementLivre: "Partiellement livré", Livre: "Livré",
};
export const STATUTS_TRAITE: Record<string, string> = {
  Emise: "Émise", Acceptee: "Acceptée", RemiseEncaissement: "Remise à l'encaissement",
  Payee: "Payée", Impayee: "Impayée", Annulee: "Annulée",
};
export const STATUTS_EF: Record<string, string> = {
  NonGeneree: "Non générée", Genere: "XML généré", Valide: "XML généré", Signe: "Signée", Envoye: "Envoyée à TTN",
  Accepte: "Validée TTN", Rejete: "Rejetée par TTN", Erreur: "Erreur d'envoi",
};
export const TYPES_ID: Record<string, string> = {
  MatriculeFiscal: "Numéro fiscal (TIN)", Cin: "Numéro national (NIN)", Passeport: "Passeport", CarteSejour: "Permis de séjour / de travail", Autre: "Autre / étranger",
};

export function badgeClass(statut: string) {
  return (
    {
      Brouillon: "b-gris", Valide: "b-bleu", PayePartiel: "b-orange", Paye: "b-vert", Annule: "b-rouge", Transforme: "b-gris", PartiellementLivre: "b-orange", Livre: "b-vert", Envoyee: "b-bleu", Transformee: "b-gris",
      Emise: "b-gris", Acceptee: "b-bleu", RemiseEncaissement: "b-orange", Payee: "b-vert", Impayee: "b-rouge", Annulee: "b-rouge",
      Genere: "b-gris", Signe: "b-bleu", Envoye: "b-orange", Accepte: "b-vert", Rejete: "b-rouge",
      PartiellementRecu: "b-orange", Facture: "b-vert", NonGeneree: "b-gris", Erreur: "b-rouge", Recu: "b-vert", Cloture: "b-gris", EnComptage: "b-orange",
      Confirme: "b-bleu", EnCours: "b-orange", Termine: "b-vert", AFaire: "b-gris", Terminee: "b-vert",
      Actif: "b-vert", Suspendu: "b-orange", Sorti: "b-gris", Resilie: "b-rouge", Demandee: "b-orange", Approuvee: "b-vert", Refusee: "b-rouge",
      EnRevue: "b-orange", Approuve: "b-bleu", EnVigueur: "b-vert", Expire: "b-rouge",
      Present: "b-vert", Retard: "b-orange", Absent: "b-rouge", Incomplet: "b-orange", Repos: "b-gris", Ferie: "b-bleu", Conge: "b-bleu", Absence: "b-bleu", NonPlanifie: "b-gris",
    } as Record<string, string>
  )[statut] ?? "b-gris";
}

export const SUIVIS: Record<string, string> = { Aucun: "Aucun", Lot: "Par lot", Serie: "Par n° de série" };
export const VALORISATIONS: Record<string, string> = {
  Cmup: "Coût moyen pondéré (CMUP)", PrixLot: "Coût réel du lot / de la série", DernierPrixAchat: "Dernier prix d'achat", Standard: "Prix d'achat standard",
};
export const MODES_PRIX: Record<string, string> = { Fixe: "Prix fixe", MargeSurCout: "Coût + taux de marge", ParLot: "Prix par lot" };
export const TYPES_MVT: Record<string, string> = {
  Reception: "Réception", Vente: "Vente", RetourClient: "Retour client", RetourFournisseur: "Retour fournisseur",
  TransfertSortie: "Transfert (sortie)", TransfertEntree: "Transfert (entrée)", AjustementEntree: "Ajustement +",
  AjustementSortie: "Ajustement −", Inventaire: "Inventaire", StockInitial: "Stock initial",
  LocationSortie: "Location (sortie)", LocationRetour: "Location (retour)",
  ConsommationFabrication: "Consommation (fabrication)", ProductionFabrication: "Production (fabrication)",
  ConsommationChantier: "Consommation (chantier)", RetourChantier: "Retour (chantier)",
  ConsommationMaintenance: "Consommation (maintenance)", RetourMaintenance: "Retour (maintenance)",
  SortieImmobilisation: "Sortie (immobilisation)", RetourImmobilisation: "Retour (immobilisation)",
};
export const STATUTS_BC: Record<string, string> = {
  Brouillon: "Brouillon", Valide: "Validé", PartiellementRecu: "Reçu partiellement", Recu: "Reçu", Cloture: "Soldé", Annule: "Annulé",
  Envoyee: "Envoyée", Transformee: "Transformée en commande",
};
/** Statuts proposés selon qu'on liste les bons de commande ou les demandes de prix fournisseurs. */
export const STATUTS_DP = ["Brouillon", "Envoyee", "Transformee", "Annule"];
export const STATUTS_INV: Record<string, string> = { EnComptage: "En comptage", Valide: "Validé", Annule: "Annulé" };
export const UNITES_LOC: Record<string, string> = { Jour: "Jour", Semaine: "Semaine", Mois: "Mois", Forfait: "Forfait" };
export const PERIODICITES_LOC: Record<string, string> = {
  Mensuelle: "Mensuelle (fin de mois)", Hebdomadaire: "Hebdomadaire", Quotidienne: "Quotidienne", FinDeContrat: "En fin de contrat", Manuelle: "Manuelle",
};
/** Module Contrats (clients, fournisseurs, partenaires). */
export const STATUTS_CONTRAT: Record<string, string> = {
  Brouillon: "En rédaction", EnRevue: "En revue", Approuve: "Approuvé", EnVigueur: "En vigueur", Suspendu: "Suspendu",
  Resilie: "Résilié", Expire: "Expiré", Annule: "Annulé",
};
export const NATURES_CONTRAT: Record<string, string> = { Client: "Client (nous fournissons)", Fournisseur: "Fournisseur (nous achetons)", Partenaire: "Partenaire", Autre: "Autre" };
export const PERIODICITES_CONTRAT: Record<string, string> = {
  Aucune: "Pas de facturation périodique", Unique: "Facturation unique", Mensuelle: "Mensuelle", Trimestrielle: "Trimestrielle",
  Semestrielle: "Semestrielle", Annuelle: "Annuelle",
};
export const ECHEANCES_CONTRAT: Record<string, string> = { Obligation: "Obligation", Livraison: "Livraison", Paiement: "Paiement", Revision: "Révision", Rappel: "Rappel" };
export const OBJETS_MESSAGE: Record<string, string> = {
  Libre: "Message libre", Devis: "Devis", CommandeClient: "Commande client", Facture: "Facture", Avoir: "Avoir", RappelPaiement: "Rappel de paiement",
  ConfirmationReglement: "Règlement reçu", BonLivraison: "Livraison", BonCommandeFournisseur: "Bon de commande fournisseur", DemandePrix: "Demande de prix",
  Prospection: "Prospection", Contrat: "Contrat",
};
export const STATUTS_MESSAGE: Record<string, string> = { Brouillon: "Brouillon", EnAttente: "En attente", Envoye: "Envoyé", Echec: "Échec", Annule: "Annulé" };
/** Couleur des badges de statut de message (classes partagées avec les autres statuts). */
export const BADGE_MESSAGE: Record<string, string> = { Brouillon: "Brouillon", EnAttente: "EnCours", Envoye: "Paye", Echec: "Annule", Annule: "Annule" };
export const LANGUES_MESSAGE: Record<string, string> = { fr: "Français", en: "English", ar: "العربية" };
export const STATUTS_CTL: Record<string, string> = { Brouillon: "Brouillon", EnCours: "En cours", Termine: "Terminé", Annule: "Annulé" };
export const qte = (v: number | null | undefined) => (v ?? 0).toLocaleString(locale, { maximumFractionDigits: 3 });
export const pct = (v: number | null | undefined) => `${(v ?? 0).toLocaleString(locale, { maximumFractionDigits: 2 })} %`;

export const STATUTS_OF: Record<string, string> = { Brouillon: "Brouillon", Confirme: "Confirmé", EnCours: "En cours", Termine: "Terminé", Annule: "Annulé" };
export const STATUTS_OPERATION: Record<string, string> = { AFaire: "À faire", EnCours: "En cours", Terminee: "Terminée" };
/** Durée en minutes affichée « 2 h 05 ». */
export function duree(min: number | null | undefined) {
  const m = Math.round(Number(min) || 0);
  return m < 60 ? `${m} min` : `${Math.floor(m / 60)} h ${String(m % 60).padStart(2, "0")}`;
}
