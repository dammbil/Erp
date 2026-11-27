import { date, money } from "../format";
import { montantEnLettres } from "../lettres";

/**
 * Gabarit de la lettre de change normalisée tunisienne (LCN, 175 × 117 mm) : position de chaque valeur en mm
 * depuis le coin haut-gauche de la formule. « pas » : largeur d'une case (RIB, une lettre par case).
 */
export type ChampTraite = {
  id: string; libelle: string; groupe: string; x: number; y: number; l?: number; taille: number; gras?: boolean; visible: boolean;
  pas?: number; debut?: number; nb?: number;
};

export const GABARIT_LCN: ChampTraite[] = [
  // Partie haute
  { id: "echeanceHaut", groupe: "Haut", libelle: "Échéance", x: 49.5, y: 17.6, l: 28, taille: 10, gras: true, visible: true },
  { id: "lieuHaut", groupe: "Haut", libelle: "A (lieu de création)", x: 86, y: 12.6, l: 28, taille: 9, visible: true },
  { id: "dateHaut", groupe: "Haut", libelle: "Le (date de création)", x: 86, y: 17.1, l: 28, taille: 9, visible: true },
  { id: "ribHautAgence", groupe: "Haut", libelle: "RIB du tiré — banque et agence (5)", x: 47.7, y: 26.4, taille: 10, gras: true, visible: true, pas: 4.6, debut: 0, nb: 5 },
  { id: "ribHautCompte", groupe: "Haut", libelle: "RIB du tiré — n° de compte (13)", x: 70.8, y: 26.4, taille: 10, gras: true, visible: true, pas: 3.47, debut: 5, nb: 13 },
  { id: "ribHautCle", groupe: "Haut", libelle: "RIB du tiré — clé (2)", x: 115.9, y: 26.4, taille: 10, gras: true, visible: true, pas: 4.56, debut: 18, nb: 2 },
  { id: "montant1", groupe: "Haut", libelle: "Montant (1)", x: 134, y: 26.2, l: 39, taille: 11, gras: true, visible: true },
  { id: "montant2", groupe: "Haut", libelle: "Montant (2)", x: 134, y: 41, l: 39, taille: 11, gras: true, visible: true },
  { id: "tireur", groupe: "Milieu", libelle: "Tireur (la société)", x: 2.6, y: 39, l: 41, taille: 8, gras: true, visible: true },
  { id: "protestableNon", groupe: "Milieu", libelle: "X dans la case « Non » (non protestable)", x: 85.4, y: 38.2, taille: 10, gras: true, visible: true },
  { id: "protestableOui", groupe: "Milieu", libelle: "X dans la case « Oui » (protestable)", x: 91.9, y: 38.2, taille: 10, gras: true, visible: true },
  { id: "ordre", groupe: "Milieu", libelle: "Payer à l'ordre de", x: 64.6, y: 41.2, l: 37, taille: 9, gras: true, visible: true },
  { id: "lettres", groupe: "Milieu", libelle: "Montant en lettres", x: 3, y: 50.6, l: 168, taille: 9, gras: true, visible: true },
  // Partie basse
  { id: "lieuBas", groupe: "Bas", libelle: "Lieu de création", x: 2.6, y: 60, l: 25, taille: 9, visible: true },
  { id: "dateBas", groupe: "Bas", libelle: "Date de création", x: 30.6, y: 60, l: 25, taille: 9, visible: true },
  { id: "echeanceBas", groupe: "Bas", libelle: "Échéance", x: 57.8, y: 60, l: 27, taille: 9, gras: true, visible: true },
  { id: "cedant", groupe: "Bas", libelle: "Nom du cédant", x: 86, y: 60, l: 50, taille: 9, visible: false },
  { id: "ribBasBanque", groupe: "Bas", libelle: "RIB du tiré — code banque (2)", x: 1.3, y: 71.4, taille: 10, gras: true, visible: true, pas: 3.9, debut: 0, nb: 2 },
  { id: "ribBasAgence", groupe: "Bas", libelle: "RIB du tiré — code agence (3)", x: 9.1, y: 71.4, taille: 10, gras: true, visible: true, pas: 3.47, debut: 2, nb: 3 },
  { id: "ribBasCompte", groupe: "Bas", libelle: "RIB du tiré — n° de compte (13)", x: 19.5, y: 71.4, taille: 10, gras: true, visible: true, pas: 3.67, debut: 5, nb: 13 },
  { id: "ribBasCle", groupe: "Bas", libelle: "RIB du tiré — clé (2)", x: 67.2, y: 71.4, taille: 10, gras: true, visible: true, pas: 3.5, debut: 18, nb: 2 },
  { id: "valeurEn", groupe: "Bas", libelle: "Valeur en", x: 91.2, y: 66.6, l: 24, taille: 8, visible: true },
  { id: "tire", groupe: "Bas", libelle: "Nom et adresse du tiré", x: 76.6, y: 76.6, l: 38, taille: 9, gras: true, visible: true },
  { id: "domiciliation", groupe: "Bas", libelle: "Domiciliation (banque, agence)", x: 118.5, y: 72.8, l: 54, taille: 9, visible: true },
  { id: "signature", groupe: "Bas", libelle: "Signature du tireur (raison sociale)", x: 119, y: 85, l: 54, taille: 8, visible: false },
  { id: "reference", groupe: "Bas", libelle: "Référence (n° de traite et facture)", x: 1.5, y: 94, l: 70, taille: 7, visible: false },
];

/** Gabarit enregistré (positions modifiées) fusionné avec le gabarit standard : un champ ajouté plus tard garde sa position par défaut. */
export function gabarit(json?: string | null): ChampTraite[] {
  let enr: Partial<ChampTraite>[] = [];
  try { enr = json ? JSON.parse(json) : []; } catch { enr = []; }
  const parId = new Map(enr.map((c) => [c.id, c]));
  return GABARIT_LCN.map((c) => {
    const e = parId.get(c.id);
    return e ? { ...c, x: num(e.x, c.x), y: num(e.y, c.y), l: e.l ?? c.l, taille: num(e.taille, c.taille), gras: e.gras ?? c.gras, visible: e.visible ?? c.visible, pas: e.pas ?? c.pas } : c;
  });
}
const num = (v: any, d: number) => (typeof v === "number" && isFinite(v) ? v : d);

/** Ne garde que ce qui diffère du gabarit standard. */
export function serialiser(champs: ChampTraite[]): string | null {
  const diff = champs.flatMap((c) => {
    const d = GABARIT_LCN.find((x) => x.id === c.id)!;
    const o: any = { id: c.id };
    for (const k of ["x", "y", "l", "taille", "gras", "visible", "pas"] as const) if (c[k] !== d[k]) o[k] = c[k];
    return Object.keys(o).length > 1 ? [o] : [];
  });
  return diff.length ? JSON.stringify(diff) : null;
}

/** Valeurs d'une traite pour chaque champ du gabarit. */
export function valeursTraite(t: any, soc: any, m: any, langue: string): Record<string, string> {
  const montant = m.montantEtoiles ? `***${money(t.montant)}***` : money(t.montant);
  const rib = (t.ribTire ?? "").replace(/\s/g, "");
  const tire = [t.nomTire, t.adresseTire].filter(Boolean).join("\n");
  return {
    echeanceHaut: date(t.dateEcheance), lieuHaut: t.lieuCreation ?? "", dateHaut: date(t.dateCreation),
    ribHaut: rib, ribBas: rib, montant1: montant, montant2: montant,
    tireur: soc.raisonSociale ?? "", protestableNon: m.protestable ? "" : "X", protestableOui: m.protestable ? "X" : "",
    ordre: soc.raisonSociale ?? "", lettres: `${montantEnLettres(t.montant, langue)}`,
    lieuBas: t.lieuCreation ?? "", dateBas: date(t.dateCreation), echeanceBas: date(t.dateEcheance), cedant: "",
    valeurEn: m.valeurEn ?? "", tire, domiciliation: [t.banque?.nom, t.agence].filter(Boolean).join(" — "),
    signature: soc.raisonSociale ?? "", reference: [`Traite ${t.numero}`, t.document?.numero && `facture ${t.document.numero}`].filter(Boolean).join(" · "),
  };
}

export function valeurChamp(c: ChampTraite, v: Record<string, string>): string {
  if (c.pas != null) return (c.id.startsWith("ribHaut") ? v.ribHaut : v.ribBas).substr(c.debut ?? 0, c.nb ?? 20);
  return v[c.id] ?? "";
}

/** Traite d'exemple pour l'aperçu et l'impression d'essai. */
export const TRAITE_EXEMPLE = {
  id: 0, numero: "TR2026-00001", montant: 1250.5, lieuCreation: "Tunis", dateCreation: "2026-11-27", dateEcheance: "2027-01-31",
  nomTire: "Clinique El Amen", adresseTire: "Avenue Habib Bourguiba\n4000 Sousse", ribTire: "08006000123456789044",
  banque: { nom: "BIAT" }, agence: "Sousse centre", document: { numero: "FA2026-00125" },
};
