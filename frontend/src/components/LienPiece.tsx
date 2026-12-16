import { ReactNode } from "react";
import { Link } from "react-router-dom";

/**
 * Lien vers la pièce d'origine d'un mouvement (stock, caisse, banque…) d'après les identifiants qu'il porte.
 * Ordre : la pièce la plus précise d'abord. Les impressions (ticket, bordereau) s'ouvrent dans un nouvel onglet.
 */
export function cheminPiece(x: any): { to: string; onglet?: boolean; titre: string } | null {
  if (!x) return null;
  if (x.consommationChantierId && x.chantierId) return { to: `/btp/chantiers/${x.chantierId}?onglet=materiaux`, titre: "Consommation de chantier" };
  if (x.bonStockId) return { to: `/stock/bons/voir/${x.bonStockId}`, titre: "Bon de stock" };
  if (x.ordreFabricationId) return { to: `/fabrication/ordres/${x.ordreFabricationId}`, titre: "Ordre de fabrication" };
  if (x.receptionId) return { to: `/achats/receptions/${x.receptionId}`, titre: "Réception" };
  if (x.inventaireId) return { to: `/stock/inventaires/${x.inventaireId}`, titre: "Inventaire" };
  if (x.factureAchatId) return { to: `/achats/factures/${x.factureAchatId}`, titre: "Facture fournisseur" };
  if (x.documentId) return { to: `/documents/voir/${x.documentId}`, titre: "Pièce de vente" };
  if (x.reglementId) return { to: `/reglements/${x.reglementId}`, titre: "Règlement client" };
  if (x.paiementFournisseurId) return { to: `/achats/paiements?id=${x.paiementFournisseurId}`, titre: "Paiement fournisseur" };
  if (x.ticketPosId) return { to: `/impression/ticket/${x.ticketPosId}`, onglet: true, titre: "Ticket de caisse" };
  if (x.bordereauId) return { to: `/impression/bordereau/${x.bordereauId}`, onglet: true, titre: "Bordereau de remise" };
  if (x.transfertId) return { to: `/caisse/transferts?id=${x.transfertId}`, titre: "Transfert de trésorerie" };
  if (x.ordrePaiementId) return { to: `/tresorerie/ordres-paiement?statut=`, titre: "Ordre de paiement" };
  if (x.sessionPosId) return { to: `/pos/sessions?id=${x.sessionPosId}`, titre: "Session de caisse" };
  return null;
}

export default function LienPiece({ x, children }: { x: any; children: ReactNode }) {
  const c = cheminPiece(x);
  if (!c || !children) return <>{children}</>;
  return c.onglet
    ? <a href={c.to} target="_blank" rel="noreferrer" title={`Ouvrir : ${c.titre}`}>{children}</a>
    : <Link to={c.to} title={`Ouvrir : ${c.titre}`}>{children}</Link>;
}
