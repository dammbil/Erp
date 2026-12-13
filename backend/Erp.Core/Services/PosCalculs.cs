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
        l.MontantRemiseGlobale = 0;
        var brut = Montant.A3(l.Quantite * l.PrixUnitaireTtc);
        l.MontantRemise = Montant.A3(brut * l.RemisePct / 100);
        l.MontantTtc = brut - l.MontantRemise;
        l.MontantHt = Montant.A3(l.MontantTtc / (1 + l.TauxTva / 100));
        l.MontantTva = l.MontantTtc - l.MontantHt;
    }

    /// <summary>
    /// Totaux du ticket ; la remise globale (%) s'applique après les remises de ligne et se répartit ligne à ligne
    /// (le récapitulatif de TVA reste exact), l'arrondi résiduel sur la plus grosse ligne.
    /// </summary>
    public static void Totaliser(TicketPos t)
    {
        foreach (var l in t.Lignes) Calculer(l);
        if (t.RemiseGlobalePct > 0)
        {
            var avant = t.Lignes.Sum(l => l.MontantTtc);
            var cible = Montant.A3(avant * t.RemiseGlobalePct / 100);
            foreach (var l in t.Lignes) l.MontantRemiseGlobale = Montant.A3(l.MontantTtc * t.RemiseGlobalePct / 100);
            var reste = cible - t.Lignes.Sum(l => l.MontantRemiseGlobale);
            if (reste != 0 && t.Lignes.Count > 0) t.Lignes.OrderByDescending(l => l.MontantTtc).First().MontantRemiseGlobale += reste;
            foreach (var l in t.Lignes)
            {
                l.MontantTtc -= l.MontantRemiseGlobale;
                l.MontantHt = Montant.A3(l.MontantTtc / (1 + l.TauxTva / 100));
                l.MontantTva = l.MontantTtc - l.MontantHt;
            }
        }
        t.Timbre = 0;
        t.TotalTtc = t.Lignes.Sum(l => l.MontantTtc);
        t.TotalHt = t.Lignes.Sum(l => l.MontantHt);
        t.TotalTva = t.Lignes.Sum(l => l.MontantTva);
        t.TotalRemise = t.Lignes.Sum(l => l.MontantRemise + l.MontantRemiseGlobale);
    }

    /// <summary>Timbre d'un ticket : paramétré (montant, total minimal du ticket hors timbre), sauf client exonéré.</summary>
    public static decimal Timbre(Parametres p, decimal totalLignes, bool exonere) =>
        p.PosTimbreActif && !exonere && p.PosTimbreMontant > 0 && totalLignes > 0 && totalLignes >= p.PosTimbreSeuil ? Montant.A3(p.PosTimbreMontant) : 0;

    /// <summary>Totaux du ticket puis timbre ajouté au TTC.</summary>
    public static void Totaliser(TicketPos t, Parametres p, bool exonere)
    {
        Totaliser(t);
        t.Timbre = Timbre(p, t.TotalTtc, exonere);
        t.TotalTtc += t.Timbre;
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
