using Erp.Core.Domain;

namespace Erp.Core.Services;

public record ResultatTarif(decimal PrixHt, decimal RemisePct, int TauxTvaId, decimal TauxTva, string Origine,
    decimal Cout = 0, decimal TauxMarge = 0);

/// <summary>
/// Détermine le prix et la remise d'un article pour un client :
/// 1) prix catalogue, 2) prix spécifique client, 3) remise client / spécifique,
/// 4) règles de remise paramétrées (la plus forte, ou cumulée si « cumulable »).
/// </summary>
public static class Tarification
{
    public static ResultatTarif Determiner(Article article, Tier? tier, IEnumerable<PrixTier> prixTiers,
        IEnumerable<RegleRemise> regles, Parametres p, DateOnly date, decimal quantite, TauxTva? tauxExonere = null, Lot? lot = null)
    {
        decimal prix = StockCalculs.PrixVente(article, lot);
        decimal remise = tier?.RemisePct ?? 0;
        var origine = article.ModePrix switch
        {
            ModePrixVente.MargeSurCout => "Coût + marge",
            ModePrixVente.ParLot when lot != null => $"Lot {lot.Numero}",
            _ => "Catalogue"
        };

        var pt = prixTiers.Where(x => tier != null && x.TierId == tier.Id && x.ArticleId == article.Id && x.EstActif(date))
            .OrderByDescending(x => x.DateDebut).FirstOrDefault();
        if (pt != null)
        {
            if (pt.PrixHt.HasValue) { prix = pt.PrixHt.Value; origine = "Prix client"; }
            if (pt.RemisePct > 0) { remise = pt.RemisePct; origine = "Prix client"; }
        }

        if (p.AppliquerReglesRemise)
        {
            var applicables = regles.Where(r => r.Actif
                    && (r.DateDebut == null || r.DateDebut <= date) && (r.DateFin == null || r.DateFin >= date)
                    && quantite >= r.QuantiteMin
                    && r.Cible switch
                    {
                        CibleRemise.Tier => tier != null && r.TierId == tier.Id,
                        CibleRemise.Famille => r.FamilleId == article.FamilleId,
                        CibleRemise.Article => r.ArticleId == article.Id,
                        _ => true
                    })
                .OrderByDescending(r => r.Priorite).ThenByDescending(r => r.Taux).ToList();
            var meilleure = applicables.FirstOrDefault();
            if (meilleure != null)
            {
                if (meilleure.Cumulable)
                    remise = Math.Round(100 - (100 - remise) * (100 - meilleure.Taux) / 100, 2);
                else if (meilleure.Taux > remise)
                    remise = meilleure.Taux;
                origine += $" + {meilleure.Libelle}";
            }
        }

        var tva = article.TauxTva;
        int tvaId = article.TauxTvaId;
        decimal taux = tva?.Taux ?? 0;
        if (tier?.ExonereTva == true)
        {
            taux = 0;
            if (tauxExonere != null) tvaId = tauxExonere.Id;
        }
        var rem = Math.Min(remise, p.RemiseMaxLigne);
        var cout = StockCalculs.CoutReference(article, lot);
        var net = prix * (1 - rem / 100);
        return new ResultatTarif(prix, rem, tvaId, taux, origine, cout, StockCalculs.Marge(net, cout).TauxMarge);
    }
}
