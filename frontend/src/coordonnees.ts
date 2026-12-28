// Contrôles de saisie des coordonnées (mêmes règles que Coordonnees.cs côté serveur) : téléphone, e-mail, code postal,
// identifiants. Chaque fonction renvoie le message d'erreur, ou null si la valeur est vide ou valide.

export type Referentiel = {
  pays: { code: string; nom: string }[];
  geographie: Record<string, { nom: string; villes: string[]; codesPostaux?: Record<string, string> }[]>;
  civilites: string[];
  fonctions: string[];
};

/** Comparaison sans majuscules ni accents (« sfax » = « Sfax », « beja » = « Béja »). */
export const memeNom = (a?: string | null, b?: string | null) =>
  !!a && !!b && a.trim().localeCompare(b.trim(), "fr", { sensitivity: "base" }) === 0;

const chiffres = (v: string) => v.replace(/[\s.\-/()]/g, "");

export function erreurTelephone(tel: string | null | undefined, pays: string | null | undefined, libelle = "Téléphone"): string | null {
  if (!tel || !tel.trim()) return null;
  let v = chiffres(tel.trim());
  if (v.startsWith("00")) v = "+" + v.slice(2);
  if (!/^\+?\d+$/.test(v)) return `${libelle} : seuls les chiffres, espaces, tirets, points et le préfixe + sont admis.`;
  if (v.startsWith("+216")) return /^[2-9]\d{7}$/.test(v.slice(4)) ? null : `${libelle} : 8 chiffres attendus après +216.`;
  if (v.startsWith("+962")) return /^(7[789]\d{7}|[2-6]\d{7})$/.test(v.slice(4)) ? null : `${libelle} : après +962, 9 chiffres pour un mobile (7X…) ou 8 pour un fixe.`;
  if (v.startsWith("+")) return v.length >= 8 && v.length <= 16 ? null : `${libelle} : 7 à 15 chiffres attendus après le +.`;
  switch ((pays ?? "").toUpperCase()) {
    case "TN": return /^[2-9]\d{7}$/.test(v) ? null : `${libelle} : un numéro tunisien comporte 8 chiffres (ex. 71 234 567) ; sinon commencez par l'indicatif (+33…).`;
    case "JO": return /^(07[789]\d{7}|0[2-6]\d{7}|7[789]\d{7})$/.test(v) ? null : `${libelle} : format jordanien 07X XXX XXXX (mobile) ou 0X XXX XXXX (fixe) ; sinon commencez par l'indicatif.`;
    default: return v.length >= 6 && v.length <= 15 ? null : `${libelle} : 6 à 15 chiffres, ou le format international (+indicatif…).`;
  }
}

const EMAIL = /^[A-Za-z0-9._%+\-']+@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)*\.[A-Za-z]{2,}$/;
export function erreurEmail(email: string | null | undefined): string | null {
  if (!email || !email.trim()) return null;
  const v = email.trim();
  return EMAIL.test(v) && !v.includes("..") ? null : "Adresse e-mail invalide : format attendu nom@domaine.tn.";
}

const CODES_POSTAUX: Record<string, [RegExp, string]> = {
  TN: [/^\d{4}$/, "4 chiffres, ex. 1002"], JO: [/^\d{5}$/, "5 chiffres, ex. 11118"],
  DZ: [/^\d{5}$/, "5 chiffres"], MA: [/^\d{5}$/, "5 chiffres"], EG: [/^\d{5}$/, "5 chiffres"], SA: [/^\d{5}(-\d{4})?$/, "5 chiffres"],
  KW: [/^\d{5}$/, "5 chiffres"], IQ: [/^\d{5}$/, "5 chiffres"], LB: [/^\d{4}( ?\d{4})?$/, "4 ou 8 chiffres"], TR: [/^\d{5}$/, "5 chiffres"],
  OM: [/^\d{3}$/, "3 chiffres"], BH: [/^\d{3,4}$/, "3 ou 4 chiffres"], FR: [/^\d{5}$/, "5 chiffres, ex. 75008"], IT: [/^\d{5}$/, "5 chiffres"],
  DE: [/^\d{5}$/, "5 chiffres"], ES: [/^\d{5}$/, "5 chiffres"], GR: [/^\d{3} ?\d{2}$/, "5 chiffres"], PT: [/^\d{4}-\d{3}$/, "1234-567"],
  BE: [/^\d{4}$/, "4 chiffres"], CH: [/^\d{4}$/, "4 chiffres"], AT: [/^\d{4}$/, "4 chiffres"], DK: [/^\d{4}$/, "4 chiffres"],
  NO: [/^\d{4}$/, "4 chiffres"], SE: [/^\d{3} ?\d{2}$/, "123 45"], PL: [/^\d{2}-\d{3}$/, "12-345"], RO: [/^\d{6}$/, "6 chiffres"],
  NL: [/^\d{4} ?[A-Za-z]{2}$/, "1234 AB"], GB: [/^[A-Za-z]{1,2}\d[A-Za-z\d]? ?\d[A-Za-z]{2}$/, "SW1A 1AA"],
  US: [/^\d{5}(-\d{4})?$/, "12345 ou 12345-6789"], CA: [/^[A-Za-z]\d[A-Za-z] ?\d[A-Za-z]\d$/, "K1A 0B1"], CN: [/^\d{6}$/, "6 chiffres"],
  IN: [/^\d{6}$/, "6 chiffres"], RU: [/^\d{6}$/, "6 chiffres"], JP: [/^\d{3}-?\d{4}$/, "123-4567"], KR: [/^\d{5}$/, "5 chiffres"],
  BR: [/^\d{5}-?\d{3}$/, "12345-678"], SN: [/^\d{5}$/, "5 chiffres"], ZA: [/^\d{4}$/, "4 chiffres"], UA: [/^\d{5}$/, "5 chiffres"],
};
export const formatCodePostal = (pays: string | null | undefined) => CODES_POSTAUX[(pays ?? "").toUpperCase()]?.[1];

export function erreurCodePostal(cp: string | null | undefined, pays: string | null | undefined): string | null {
  if (!cp || !cp.trim()) return null;
  const f = CODES_POSTAUX[(pays ?? "").toUpperCase()];
  if (f) return f[0].test(cp.trim()) ? null : `Code postal invalide pour ce pays : ${f[1]}.`;
  return /^[A-Za-z0-9][A-Za-z0-9 -]{1,9}$/.test(cp.trim()) ? null : "Code postal invalide.";
}

// Matricule fiscal tunisien : 7 chiffres + clé / code TVA (A, B, D, N, P) / catégorie (C, E, M, N, P) / établissement (3 chiffres)
const MF = /^(\d{6,7})([A-Z])(?:([A-Z])([A-Z])(\d{3})?)?$/;
export function erreurMatriculeTn(mf: string | null | undefined): string | null {
  if (!mf || !mf.trim()) return null;
  const v = mf.toUpperCase().replace(/[\s/\-.\\_]/g, "");
  const m = MF.exec(v);
  if (!m) {
    const d = /^(\d*)/.exec(v)![1].length;
    if (d < 6 || d > 7) return `Matricule fiscal : 7 chiffres attendus au début (ici ${d}).`;
    return "Matricule fiscal invalide : format 1234567A/A/M/000 (clé, code TVA, catégorie, n° d'établissement).";
  }
  if (m[3]) {
    const tva = "ABDNP", cat = "CEMNP";
    const ok = (tva.includes(m[3]) && cat.includes(m[4])) || (tva.includes(m[4]) && cat.includes(m[3]));
    if (!ok) return "Matricule fiscal : code TVA (A, B, D, N ou P) ou catégorie (M, P, C, N ou E) inconnus.";
  }
  return null;
}

/** Édition : TN (le serveur contrôle le matricule tunisien pour tout tiers) ou JO (contrôle selon le pays du tiers). */
export const EDITION: "TN" | "JO" = "TN";

/** Identifiant fiscal : matricule tunisien, TIN jordanien (6 à 15 chiffres) ; libre pour les autres pays en édition jordanienne. */
export function erreurIdentifiantFiscal(v: string | null | undefined, pays: string | null | undefined): string | null {
  if (!v || !v.trim()) return null;
  const p = (pays ?? "").toUpperCase();
  if (EDITION === "TN" || p === "TN") {
    const e = erreurMatriculeTn(v);
    return e && p !== "TN" && p !== "" ? `${e} Pour un identifiant étranger, choisissez le type « Autre / étranger ».` : e;
  }
  if (p === "JO" || p === "") {
    const n = v.replace(/[\s/\-.\\_]/g, "");
    if (!/^\d+$/.test(n)) return "Numéro fiscal (TIN) : chiffres seulement.";
    return n.length >= 6 && n.length <= 15 ? null : `Numéro fiscal (TIN) : 6 à 15 chiffres attendus (ici ${n.length}).`;
  }
  return null;
}

/** CIN (TN : 8 chiffres ; JO : n° national à 10 chiffres), passeport, carte de séjour, autre. */
export function erreurIdentifiant(type: string, valeur: string | null | undefined, pays: string | null | undefined): string | null {
  if (!valeur || !valeur.trim() || type === "MatriculeFiscal") return null;
  const v = valeur.trim().toUpperCase().replace(/[\s.-]/g, "");
  const p = (pays ?? "").toUpperCase();
  switch (type) {
    case "Cin":
      if (p === "JO") return /^\d{10}$/.test(v) ? null : "Numéro national : 10 chiffres attendus.";
      if (p === "TN" || p === "") return /^\d{8}$/.test(v) ? null : "CIN : la carte d'identité tunisienne comporte 8 chiffres.";
      return /^[A-Z0-9]{5,20}$/.test(v) ? null : "N° d'identité : 5 à 20 lettres ou chiffres.";
    case "Passeport": return /^[A-Z0-9]{6,12}$/.test(v) ? null : "Passeport : 6 à 12 lettres ou chiffres.";
    case "CarteSejour": return /^[A-Z0-9]{5,20}$/.test(v) ? null : "Carte de séjour : 5 à 20 lettres ou chiffres.";
    default: return v.length >= 3 ? null : "Identifiant trop court.";
  }
}

/** Types d'identifiant autorisés : une société s'identifie par son matricule fiscal ou un identifiant étranger. */
export const identifiantsPour = (typePersonne: string) =>
  typePersonne === "Morale" ? ["MatriculeFiscal", "Autre"] : ["Cin", "Passeport", "CarteSejour", "MatriculeFiscal", "Autre"];

/** Type de personne d'une fiche ancienne (non renseigné) : forme juridique, prénom ou pièce d'identité. */
export function typePersonneDeduit(t: any, formes?: any[]): "Physique" | "Morale" {
  if (t.typePersonne) return t.typePersonne;
  const fj = formes?.find((f) => f.id === t.formeJuridiqueId);
  if (fj?.typePersonne) return fj.typePersonne;
  return t.prenom || ["Cin", "Passeport", "CarteSejour"].includes(t.typeIdentifiant) ? "Physique" : "Morale";
}
