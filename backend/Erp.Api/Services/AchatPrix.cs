using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record PrixAchatPropose(decimal PrixUnitaireHt, decimal RemisePct, string Source, DateOnly? Date, string? Reference);

/// <summary>Prix d'achat proposé pour un article chez un fournisseur.</summary>
public static class AchatPrix
{
    /// <summary>
    /// Dernier prix réellement pratiqué par ce fournisseur : facture validée, réception ou bon de commande le plus récent ;
    /// à défaut le prix de la fiche article-fournisseur, puis le dernier prix d'achat ou le prix d'achat de l'article.
    /// </summary>
    public static async Task<PrixAchatPropose> Dernier(ErpDbContext db, int articleId, int? fournisseurId)
    {
        var af = fournisseurId == null ? null : await db.ArticleFournisseurs.AsNoTracking().FirstOrDefaultAsync(x => x.ArticleId == articleId && x.FournisseurId == fournisseurId);
        if (fournisseurId != null)
        {
            var candidats = new List<PrixAchatPropose>();
            var fac = await db.LignesFactureAchat.AsNoTracking()
                .Where(l => l.ArticleId == articleId && db.FacturesAchat.Any(f => f.Id == l.FactureAchatId && f.FournisseurId == fournisseurId && !f.EstAvoir
                            && f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee))
                .Select(l => new { l.PrixUnitaireHt, l.RemisePct, Date = db.FacturesAchat.Where(f => f.Id == l.FactureAchatId).Select(f => f.Date).First(), l.Id })
                .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).FirstOrDefaultAsync();
            if (fac != null) candidats.Add(new(fac.PrixUnitaireHt, fac.RemisePct, "facture", fac.Date, af?.Reference));
            var rec = await db.LignesReception.AsNoTracking()
                .Where(l => l.ArticleId == articleId && db.Receptions.Any(r => r.Id == l.ReceptionId && r.FournisseurId == fournisseurId && !r.Annulee))
                .Select(l => new { l.CoutUnitaire, Date = db.Receptions.Where(r => r.Id == l.ReceptionId).Select(r => r.Date).First(), l.Id })
                .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).FirstOrDefaultAsync();
            if (rec != null) candidats.Add(new(rec.CoutUnitaire, 0, "réception", rec.Date, af?.Reference));
            var bc = await db.LignesBonCommande.AsNoTracking()
                .Where(l => l.ArticleId == articleId && db.BonsCommande.Any(b => b.Id == l.BonCommandeId && b.FournisseurId == fournisseurId && b.Statut != StatutBonCommande.Annule && !b.EstDemandePrix))
                .Select(l => new { l.PrixUnitaireHt, l.RemisePct, Date = db.BonsCommande.Where(b => b.Id == l.BonCommandeId).Select(b => b.Date).First(), l.Id })
                .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).FirstOrDefaultAsync();
            if (bc != null) candidats.Add(new(bc.PrixUnitaireHt, bc.RemisePct, "commande", bc.Date, af?.Reference));
            // À date égale : facture, puis réception, puis commande
            var meilleur = candidats.OrderByDescending(c => c.Date).FirstOrDefault();
            if (meilleur != null) return meilleur;
            if (af != null && af.PrixAchatHt > 0) return new(af.PrixAchatHt, af.RemisePct, "fiche fournisseur", null, af.Reference);
        }
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == articleId);
        return new(a == null ? 0 : a.DernierPrixAchat > 0 ? a.DernierPrixAchat : a.PrixAchatHt, 0, "article", null, af?.Reference ?? a?.ReferenceFournisseur);
    }
}
