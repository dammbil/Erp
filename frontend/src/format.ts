export const money = (v: number | null | undefined, d = 3) =>
  (v ?? 0).toLocaleString("fr-FR", { minimumFractionDigits: d, maximumFractionDigits: d });

export const date = (v?: string | null) => (v ? new Date(v + (v.length === 10 ? "T00:00:00" : "")).toLocaleDateString("fr-FR") : "");

export const today = () => new Date().toISOString().slice(0, 10);

export const addDays = (iso: string, n: number) => {
  const d = new Date(iso + "T00:00:00");
  d.setDate(d.getDate() + n);
  return d.toISOString().slice(0, 10);
};

export const r3 = (v: number) => Math.round((v + Number.EPSILON) * 1000) / 1000;

export const TYPES_DOC: Record<string, string> = { Devis: "Devis", Facture: "Facture", Avoir: "Avoir" };
export const SLUG_TYPE: Record<string, string> = { devis: "Devis", factures: "Facture", avoirs: "Avoir" };
export const TYPE_SLUG: Record<string, string> = { Devis: "devis", Facture: "factures", Avoir: "avoirs" };

export const STATUTS_DOC: Record<string, string> = {
  Brouillon: "Brouillon", Valide: "Validé", PayePartiel: "Payé partiellement", Paye: "Payé",
  Annule: "Annulé", Transforme: "Transformé",
};
export const STATUTS_TRAITE: Record<string, string> = {
  Emise: "Émise", Acceptee: "Acceptée", RemiseEncaissement: "Remise à l'encaissement",
  Payee: "Payée", Impayee: "Impayée", Annulee: "Annulée",
};
export const STATUTS_EF: Record<string, string> = {
  Genere: "Générée", Valide: "Conforme XSD", Signe: "Signée", Envoye: "Déposée", Accepte: "Acceptée TTN", Rejete: "Rejetée",
};
export const TYPES_ID: Record<string, string> = {
  MatriculeFiscal: "Matricule fiscal", Cin: "CIN", Passeport: "Passeport", CarteSejour: "Carte de séjour", Autre: "Autre / étranger",
};

export function badgeClass(statut: string) {
  return (
    {
      Brouillon: "b-gris", Valide: "b-bleu", PayePartiel: "b-orange", Paye: "b-vert", Annule: "b-rouge", Transforme: "b-gris",
      Emise: "b-gris", Acceptee: "b-bleu", RemiseEncaissement: "b-orange", Payee: "b-vert", Impayee: "b-rouge", Annulee: "b-rouge",
      Genere: "b-gris", Signe: "b-bleu", Envoye: "b-orange", Accepte: "b-vert", Rejete: "b-rouge",
    } as Record<string, string>
  )[statut] ?? "b-gris";
}
