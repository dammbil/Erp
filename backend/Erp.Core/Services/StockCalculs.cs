using Erp.Core.Domain;

namespace Erp.Core.Services;

public record LotDisponible(int? LotId, int? ZoneId, decimal Quantite, DateOnly? DateExpiration, DateOnly DateReception);
public record Allocation(int? LotId, int? ZoneId, decimal Quantite);
public record ResultatMarge(decimal Marge, decimal TauxMarge, decimal TauxMarque, decimal Coefficient);
public record PropositionReappro(decimal Projete, decimal AQuantiteCommander, bool SousMinimum);

/// <summary>Règles de gestion du stock, sans accès base (testées dans Erp.Core.Checks).</summary>
public static class StockCalculs
{
    /// <summary>Coût moyen unitaire pondéré après une entrée.</summary>
    public static decimal NouveauCmup(decimal qteAvant, decimal cmupAvant, decimal qteEntree, decimal coutEntree)
    {
        if (qteEntree <= 0) return cmupAvant;
        if (qteAvant <= 0) return Montant.A3(coutEntree);
        return Montant.A3((qteAvant * cmupAvant + qteEntree * coutEntree) / (qteAvant + qteEntree));
    }

    /// <summary>
    /// Répartit une sortie sur les lots disponibles.
    /// FEFO : date d'expiration la plus proche d'abord ; sinon FIFO : réception la plus ancienne.
    /// Les lots expirés sont exclus si <paramref name="exclureExpires"/>.
    /// </summary>
    public static List<Allocation> Allouer(IEnumerable<LotDisponible> dispo, decimal quantite, bool fefo, DateOnly aujourdhui,
        bool exclureExpires = true)
    {
        var lots = dispo.Where(l => l.Quantite > 0 && (!exclureExpires || l.DateExpiration == null || l.DateExpiration >= aujourdhui));
        lots = fefo
            ? lots.OrderBy(l => l.DateExpiration ?? DateOnly.MaxValue).ThenBy(l => l.DateReception)
            : lots.OrderBy(l => l.DateReception).ThenBy(l => l.DateExpiration ?? DateOnly.MaxValue);
        var res = new List<Allocation>();
        var reste = quantite;
        foreach (var l in lots)
        {
            if (reste <= 0) break;
            var q = Math.Min(reste, l.Quantite);
            res.Add(new Allocation(l.LotId, l.ZoneId, q));
            reste -= q;
        }
        if (reste > 0) res.Add(new Allocation(null, null, reste)); // manquant : à refuser ou à passer en négatif
        return res;
    }

    public static ResultatMarge Marge(decimal prixVenteHt, decimal cout)
    {
        var m = prixVenteHt - cout;
        return new ResultatMarge(Montant.A3(m),
            cout == 0 ? 0 : Math.Round(m / cout * 100, 2),
            prixVenteHt == 0 ? 0 : Math.Round(m / prixVenteHt * 100, 2),
            cout == 0 ? 0 : Math.Round(prixVenteHt / cout, 4));
    }

    /// <summary>Prix de vente HT à partir d'un coût et d'un taux de marge sur coût.</summary>
    public static decimal PrixDepuisMarge(decimal cout, decimal tauxMarge) => Montant.A3(cout * (1 + tauxMarge / 100));

    /// <summary>Prix à partir d'un taux de marque (marge sur prix de vente).</summary>
    public static decimal PrixDepuisMarque(decimal cout, decimal tauxMarque) =>
        tauxMarque >= 100 ? 0 : Montant.A3(cout / (1 - tauxMarque / 100));

    /// <summary>Coût unitaire de référence selon la méthode de valorisation.</summary>
    public static decimal CoutReference(Article a, Lot? lot = null) => a.Valorisation switch
    {
        ModeValorisation.PrixLot when lot != null => lot.CoutUnitaire,
        ModeValorisation.DernierPrixAchat => a.DernierPrixAchat,
        ModeValorisation.Standard => a.PrixAchatHt,
        _ => a.CoutMoyen > 0 ? a.CoutMoyen : a.PrixAchatHt
    };

    /// <summary>Prix de vente catalogue HT selon le mode de prix de l'article (et le lot éventuel).</summary>
    public static decimal PrixVente(Article a, Lot? lot = null)
    {
        switch (a.ModePrix)
        {
            case ModePrixVente.ParLot when lot != null:
                return lot.PrixVenteHt ?? PrixDepuisMarge(lot.CoutUnitaire, a.TauxMarge);
            case ModePrixVente.MargeSurCout:
            case ModePrixVente.ParLot:
                var c = CoutReference(a, lot);
                return c > 0 ? PrixDepuisMarge(c, a.TauxMarge) : a.PrixVenteHt;
            default:
                return a.PrixVenteHt;
        }
    }

    /// <summary>
    /// Proposition de réapprovisionnement min/max : si le stock projeté (stock + commandes en cours)
    /// est inférieur ou égal au minimum, on commande jusqu'au maximum, en respectant la quantité
    /// minimale et le multiple de commande du fournisseur.
    /// </summary>
    public static PropositionReappro Reappro(decimal stock, decimal enCommande, decimal min, decimal max,
        decimal qteMinCommande = 0, decimal multiple = 0)
    {
        var projete = stock + enCommande;
        if (max <= 0 && min <= 0) return new(projete, 0, false);
        if (projete > min) return new(projete, 0, false);
        var cible = max > min ? max : min;
        var q = cible - projete;
        if (q <= 0) return new(projete, 0, true);
        if (qteMinCommande > 0 && q < qteMinCommande) q = qteMinCommande;
        if (multiple > 0) q = Math.Ceiling(q / multiple) * multiple;
        return new(projete, q, true);
    }

    /// <summary>Produit cartésien des valeurs d'attributs : une combinaison par variante.</summary>
    public static List<List<(int AttributId, int ValeurId)>> Combinaisons(IReadOnlyList<(int AttributId, IReadOnlyList<int> Valeurs)> attributs)
    {
        var res = new List<List<(int, int)>> { new() };
        foreach (var (attr, valeurs) in attributs.Where(a => a.Valeurs.Count > 0))
            res = res.SelectMany(c => valeurs.Select(v => new List<(int, int)>(c) { (attr, v) })).ToList();
        return res.Where(c => c.Count > 0).ToList();
    }

    public static IEnumerable<string> DecouperSeries(string? texte) =>
        (texte ?? "").Split(new[] { ',', ';', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    public static bool ExpireBientot(DateOnly? exp, DateOnly aujourdhui, int jours) => exp != null && exp <= aujourdhui.AddDays(jours);
}
