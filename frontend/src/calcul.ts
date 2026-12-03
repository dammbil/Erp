import { r3 } from "./format";

/** Aperçu des totaux côté écran (même algorithme que le serveur, qui reste la référence). */
export function calculer(doc: any, parametres: any, tier: any) {
  const lignes = (doc.lignes ?? []).map((l: any) => {
    const brut = r3((l.quantite || 0) * (l.prixUnitaireHt || 0));
    const remise = r3((brut * (l.remisePct || 0)) / 100);
    return { ...l, brut, remise, ht: brut - remise, taux: tier?.exonereTva ? 0 : l.tauxTvaValeur ?? 0 };
  });
  const rg = doc.remiseGlobalePct || 0;
  const parTaux = new Map<number, number>();
  lignes.forEach((l: any) => parTaux.set(l.taux, (parTaux.get(l.taux) ?? 0) + l.ht));
  const recap = [...parTaux.entries()].sort((a, b) => a[0] - b[0]).map(([taux, ht]) => {
    const base = r3(ht * (1 - rg / 100));
    return { taux, base, montant: r3((base * taux) / 100) };
  });
  const brut = lignes.reduce((s: number, l: any) => s + l.brut, 0);
  const remLignes = lignes.reduce((s: number, l: any) => s + l.remise, 0);
  const htLignes = lignes.reduce((s: number, l: any) => s + l.ht, 0);
  const ht = recap.reduce((s, r) => s + r.base, 0);
  const tva = recap.reduce((s, r) => s + r.montant, 0);
  const timbreOk = parametres?.timbreActif && doc.type !== "Devis" && doc.type !== "Commande" && (doc.type !== "Avoir" || parametres?.timbreSurAvoir)
    && (tier ? tier.soumisTimbre && !tier.regimeFiscal?.exonereTimbre : true);
  const timbre = timbreOk && doc.appliquerTimbre ? parametres.timbreMontant : 0;
  return { lignes, recap, brut: r3(brut), remLignes: r3(remLignes), remGlobale: r3(htLignes - ht), ht: r3(ht), tva: r3(tva), timbre, ttc: r3(ht + tva + timbre) };
}
