using Erp.Core.Domain;

namespace Erp.Core.Services;

public record LigneRecapTva(decimal Taux, decimal Base, decimal Montant);

/// <summary>Calcul des totaux d'un devis / facture / avoir.</summary>
public static class CalculDocument
{
    /// <summary>
    /// Recalcule les lignes et les totaux.
    /// Ordre : brut → remise ligne → remise globale (répartie par taux) → TVA par taux → timbre.
    /// </summary>
    public static void Recalculer(Document doc, Parametres p, Tier? tier = null)
    {
        tier ??= doc.Tier;
        int ordre = 1;
        foreach (var l in doc.Lignes.OrderBy(x => x.Ordre))
        {
            l.Ordre = ordre++;
            if (doc.ExonereTva) l.TauxTvaValeur = 0;
            l.RemisePct = Math.Clamp(l.RemisePct, 0, p.RemiseMaxLigne);
            l.MontantBrut = Montant.A3(l.Quantite * l.PrixUnitaireHt);
            l.MontantRemise = Montant.A3(l.MontantBrut * l.RemisePct / 100);
            l.MontantHt = l.MontantBrut - l.MontantRemise;
            l.MontantTva = Montant.A3(l.MontantHt * (1 - doc.RemiseGlobalePct / 100) * l.TauxTvaValeur / 100);
            l.MontantTtc = l.MontantHt + l.MontantTva;
        }

        doc.RemiseGlobalePct = Math.Clamp(doc.RemiseGlobalePct, 0, p.RemiseMaxGlobale);
        doc.TotalBrutHt = doc.Lignes.Sum(l => l.MontantBrut);
        doc.TotalRemiseLignes = doc.Lignes.Sum(l => l.MontantRemise);
        var htLignes = doc.Lignes.Sum(l => l.MontantHt);

        var recap = RecapTva(doc);
        doc.TotalHt = recap.Sum(r => r.Base);
        doc.TotalRemiseGlobale = htLignes - doc.TotalHt;
        doc.TotalTva = recap.Sum(r => r.Montant);

        var timbreApplicable = p.TimbreActif && doc.Type is TypeDocument.Facture or TypeDocument.Avoir
            && (doc.Type != TypeDocument.Avoir || p.TimbreSurAvoir)
            && (tier?.AppliqueTimbre ?? true);
        if (!timbreApplicable) doc.AppliquerTimbre = false;
        doc.MontantTimbre = doc.AppliquerTimbre ? p.TimbreMontant : 0;
        doc.TotalTtc = doc.TotalHt + doc.TotalTva + doc.MontantTimbre;
        doc.RetenuePrevue = doc.Type == TypeDocument.Facture && doc.TauxRetenue != null
            ? CalculerRetenue(doc.TauxRetenue, doc.TotalHt, doc.TotalTva, doc.TotalTtc)
            : 0;
    }

    /// <summary>Base et TVA par taux, après remise globale.</summary>
    public static List<LigneRecapTva> RecapTva(Document doc) =>
        doc.Lignes.GroupBy(l => l.TauxTvaValeur).OrderBy(g => g.Key)
            .Select(g =>
            {
                var ht = g.Sum(l => l.MontantHt);
                var baseHt = Montant.A3(ht * (1 - doc.RemiseGlobalePct / 100));
                return new LigneRecapTva(g.Key, baseHt, Montant.A3(baseHt * g.Key / 100));
            }).ToList();

    /// <summary>
    /// Retenue à la source : appliquée si le TTC de la facture ou le total TTC du paiement (<paramref name="totalPaiement"/>,
    /// plusieurs factures réglées ensemble) atteint le seuil du taux.
    /// </summary>
    public static decimal CalculerRetenue(TauxRetenue t, decimal ht, decimal tva, decimal ttc, decimal? totalPaiement = null)
    {
        if (!SeuilAtteint(t, ttc, totalPaiement)) return 0;
        var b = t.Base switch { BaseRetenue.HT => ht, BaseRetenue.TVA => tva, _ => ttc };
        return Montant.A3(b * t.Taux / 100);
    }

    /// <summary>
    /// Retenue d'un règlement partiel : calculée sur le montant payé (<paramref name="part"/>) et non sur toute la facture ;
    /// base HT ou TVA au prorata de la part dans le TTC. Le seuil s'apprécie toujours sur la facture ou le total du paiement.
    /// </summary>
    public static decimal CalculerRetenuePart(TauxRetenue t, decimal ht, decimal tva, decimal ttc, decimal part, decimal? totalPaiement = null)
    {
        if (part <= 0 || ttc <= 0 || !SeuilAtteint(t, ttc, totalPaiement)) return 0;
        var ratio = Math.Min(1, part / ttc);
        var b = t.Base switch { BaseRetenue.HT => ht * ratio, BaseRetenue.TVA => tva * ratio, _ => part };
        return Montant.A3(b * t.Taux / 100);
    }

    /// <summary>
    /// Solde d'une facture déjà réglée en partie : encaissé + retenue (calculée sur l'encaissé, comme pour les règlements
    /// partiels) = reste à payer. Renvoie la retenue ; l'encaissé est reste − retenue.
    /// </summary>
    public static decimal CalculerRetenueSolde(TauxRetenue t, decimal ht, decimal tva, decimal ttc, decimal reste, decimal? totalPaiement = null)
    {
        if (reste <= 0 || ttc <= 0 || !SeuilAtteint(t, ttc, totalPaiement)) return 0;
        var k = t.Taux / 100 * t.Base switch { BaseRetenue.HT => ht / ttc, BaseRetenue.TVA => tva / ttc, _ => 1m };
        var encaisse = Montant.A3(reste / (1 + k));
        return reste - encaisse;
    }

    /// <summary>Seuil du taux atteint par la facture ou par le total du paiement.</summary>
    public static bool SeuilAtteint(TauxRetenue t, decimal ttcFacture, decimal? totalPaiement) =>
        t.Seuil <= 0 || ttcFacture >= t.Seuil || (totalPaiement ?? 0) >= t.Seuil;

    /// <summary>Met à jour le statut de paiement d'une facture/avoir à partir du montant réglé.</summary>
    public static void MajStatutPaiement(Document doc)
    {
        if (doc.Statut is StatutDocument.Brouillon or StatutDocument.Annule or StatutDocument.Transforme) return;
        if (doc.Type is TypeDocument.Devis or TypeDocument.Commande) return;
        if (doc.MontantRegle <= 0) doc.Statut = StatutDocument.Valide;
        else if (doc.MontantRegle >= doc.TotalTtc) doc.Statut = StatutDocument.Paye;
        else doc.Statut = StatutDocument.PayePartiel;
    }

    /// <summary>Répartit un montant en N échéances (le reliquat d'arrondi sur la dernière).</summary>
    public static List<(DateOnly Echeance, decimal Montant)> Echeancier(decimal total, int nb, DateOnly premiere, int intervalleJours)
    {
        nb = Math.Max(1, nb);
        var part = Montant.A3(total / nb);
        var res = new List<(DateOnly, decimal)>();
        for (int i = 0; i < nb; i++)
        {
            var m = i == nb - 1 ? total - part * (nb - 1) : part;
            res.Add((premiere.AddDays(intervalleJours * i), m));
        }
        return res;
    }
}
