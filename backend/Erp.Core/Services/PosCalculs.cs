using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Calculs du point de vente : prix en TTC, TVA extraite du TTC, rendu de monnaie.</summary>
public static class PosCalculs
{
    /// <summary>Prix catalogue TTC d'un article (prix de vente HT selon son mode de prix + TVA).</summary>
    public static decimal PrixTtc(Article a, decimal tauxTva) => Montant.A3(StockCalculs.PrixVente(a) * (1 + tauxTva / 100));

    /// <summary>Ligne : TTC = qté × PU TTC − remise ; HT = TTC / (1 + taux) ; TVA = TTC − HT.</summary>
    public static void Calculer(LigneTicket l)
    {
        var brut = Montant.A3(l.Quantite * l.PrixUnitaireTtc);
        l.MontantRemise = Montant.A3(brut * l.RemisePct / 100);
        l.MontantTtc = brut - l.MontantRemise;
        l.MontantHt = Montant.A3(l.MontantTtc / (1 + l.TauxTva / 100));
        l.MontantTva = l.MontantTtc - l.MontantHt;
    }

    public static void Totaliser(TicketPos t)
    {
        foreach (var l in t.Lignes) Calculer(l);
        t.TotalTtc = t.Lignes.Sum(l => l.MontantTtc);
        t.TotalHt = t.Lignes.Sum(l => l.MontantHt);
        t.TotalTva = t.Lignes.Sum(l => l.MontantTva);
        t.TotalRemise = t.Lignes.Sum(l => l.MontantRemise);
    }

    /// <summary>
    /// Contrôle des paiements : la monnaie se rend sur les espèces uniquement. Renvoie un message d'erreur, ou null avec le rendu.
    /// </summary>
    public static string? ControlerPaiement(decimal total, decimal especes, decimal autres, out decimal rendu)
    {
        var paye = especes + autres;
        rendu = 0;
        if (paye + 0.0005m < total) return $"Paiement insuffisant : {paye:0.000} pour {total:0.000}.";
        rendu = Montant.A3(paye - total);
        if (rendu > especes + 0.0005m) { rendu = 0; return "La monnaie ne se rend que sur les espèces : les autres paiements dépassent le total."; }
        return null;
    }

    /// <summary>Récapitulatif de TVA du ticket (taux → base HT, TVA, TTC).</summary>
    public static List<(decimal Taux, decimal Ht, decimal Tva, decimal Ttc)> RecapTva(IEnumerable<LigneTicket> lignes) =>
        lignes.GroupBy(l => l.TauxTva).OrderBy(g => g.Key)
            .Select(g => (g.Key, g.Sum(l => l.MontantHt), g.Sum(l => l.MontantTva), g.Sum(l => l.MontantTtc))).ToList();
}
