using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record AttributChoisi(int AttributId, List<int> ValeurIds);
public record GenerationVariantes(List<AttributChoisi> Attributs, string Separateur = "-");

public class ArticleService(ErpDbContext db, SequenceService sequences)
{
    static void SansNavigations(Article a)
    {
        a.Famille = null; a.Unite = null; a.TauxTva = null; a.Modele = null; a.FournisseurPrincipal = null;
        a.Attributs = new(); a.ValeursVariante = new();
    }

    async Task Valider(Article a, Article? existant)
    {
        if (string.IsNullOrWhiteSpace(a.Designation)) throw new ErreurMetier("La désignation est obligatoire.");
        if (!string.IsNullOrWhiteSpace(a.CodeBarre) && await db.Articles.AnyAsync(x => x.CodeBarre == a.CodeBarre && x.Id != a.Id))
            throw new ErreurMetier("Ce code-barres est déjà attribué à un autre article.");
        if (a.Type == TypeArticle.Prestation) { a.GereStock = false; a.Suivi = TypeSuivi.Aucun; a.GereExpiration = false; }
        if (!a.GereStock) a.Suivi = TypeSuivi.Aucun;
        if (a.Suivi == TypeSuivi.Aucun) a.GereExpiration = false;
        if (a.ModePrix == ModePrixVente.ParLot && a.Suivi != TypeSuivi.Lot)
            throw new ErreurMetier("Le prix « par lot » nécessite un suivi par lot.");
        if (a.Valorisation == ModeValorisation.PrixLot && a.Suivi == TypeSuivi.Aucun)
            throw new ErreurMetier("La valorisation « coût du lot » nécessite un suivi par lot ou par n° de série.");
        if (a.StockMax > 0 && a.StockMin > a.StockMax) throw new ErreurMetier("Le stock minimum dépasse le stock maximum.");
        if (!Enum.IsDefined(a.Usage)) throw new ErreurMetier("Usage de l'article inconnu.");
        a.Image = ImageArticle.Valider(a.Image);
        if (existant != null && (existant.Suivi != a.Suivi || existant.GereStock != a.GereStock)
            && await db.Mouvements.AnyAsync(m => m.ArticleId == a.Id))
            throw new ErreurMetier("Le mode de suivi (lot / série / stock) ne peut plus être changé : l'article a des mouvements de stock.");
        if (a.TauxTvaId == 0) a.TauxTvaId = (await db.TauxTva.OrderByDescending(t => t.ParDefaut).FirstAsync()).Id;
        // Code en dernier : un numéro automatique n'est consommé que si la fiche est valide.
        a.Code = (a.Code ?? "").Trim();
        if (existant == null)
            a.Code = await sequences.Code(SequenceArticle(a), a.Code, c => db.Articles.AnyAsync(x => x.Code == c), await sequences.Jetons(a.FamilleId));
        else if (string.IsNullOrWhiteSpace(a.Code) || await sequences.Mode(SequenceArticle(existant)) == ModeCodification.Automatique) a.Code = existant.Code;
        if (await db.Articles.AnyAsync(x => x.Code == a.Code && x.Id != a.Id)) throw new ErreurMetier("Ce code article existe déjà.");
    }

    public static string SequenceArticle(Article a) => a.Type == TypeArticle.Prestation ? "PRE" : "ART";

    public async Task<Article> Creer(Article a)
    {
        a.Id = 0;
        SansNavigations(a);
        await Valider(a, null);
        a.CoutMoyen = a.CoutMoyen > 0 ? a.CoutMoyen : a.PrixAchatHt;
        db.Articles.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    public async Task<Article> Modifier(int id, Article saisie)
    {
        var a = await db.Articles.FindAsync(id) ?? throw new ErreurMetier("Article introuvable.");
        saisie.Id = id;
        SansNavigations(saisie);
        // Champs gérés par le système
        saisie.CoutMoyen = a.CoutMoyen; saisie.DernierPrixAchat = a.DernierPrixAchat;
        saisie.EstModele = a.EstModele; saisie.ModeleId = a.ModeleId;
        await Valider(saisie, a);
        db.Entry(a).CurrentValues.SetValues(saisie);
        await db.SaveChangesAsync();
        return a;
    }

    /// <summary>Supprime l'article, ou le désactive s'il a un historique.</summary>
    public async Task<string?> Supprimer(int id)
    {
        var a = await db.Articles.FindAsync(id) ?? throw new ErreurMetier("Article introuvable.");
        var ids = await db.Articles.Where(x => x.ModeleId == id).Select(x => x.Id).ToListAsync();
        ids.Add(id);
        var historique = await db.LignesDocument.AnyAsync(l => l.ArticleId != null && ids.Contains(l.ArticleId.Value))
                         || await db.Mouvements.AnyAsync(m => ids.Contains(m.ArticleId))
                         || await db.LignesBonCommande.AnyAsync(l => ids.Contains(l.ArticleId))
                         || await db.LignesReception.AnyAsync(l => ids.Contains(l.ArticleId))
                         || await db.LignesFactureAchat.AnyAsync(l => l.ArticleId != null && ids.Contains(l.ArticleId.Value))
                         || await db.LignesTicket.AnyAsync(l => ids.Contains(l.ArticleId))
                         || await db.LignesContratLocation.AnyAsync(l => l.ArticleId != null && ids.Contains(l.ArticleId.Value))
                         || await db.LignesDemandeTransfert.AnyAsync(l => ids.Contains(l.ArticleId))
                         || await db.LignesBonStock.AnyAsync(l => l.ArticleId != null && ids.Contains(l.ArticleId.Value))
                         || await db.Nomenclatures.AnyAsync(n => ids.Contains(n.ArticleId))
                         || await db.ComposantsNomenclature.AnyAsync(c => ids.Contains(c.ArticleId))
                         || await db.OrdresFabrication.AnyAsync(o => ids.Contains(o.ArticleId))
                         || await db.ComposantsOf.AnyAsync(c => ids.Contains(c.ArticleId));
        if (historique)
        {
            await db.Articles.Where(x => ids.Contains(x.Id)).ExecuteUpdateAsync(x => x.SetProperty(p => p.Actif, false));
            return "Article utilisé (pièces de vente, d'achat, de stock, tickets, locations ou fabrication) : il a été désactivé, ainsi que ses variantes, pour garder l'historique.";
        }
        db.Articles.RemoveRange(await db.Articles.Where(x => x.ModeleId == id).ToListAsync());
        db.Articles.Remove(a);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Génère les variantes manquantes d'un article modèle (produit cartésien des valeurs choisies).
    /// Les variantes héritent de toutes les caractéristiques du modèle ; leur code = code modèle + codes des valeurs.
    /// </summary>
    public async Task<List<Article>> GenererVariantes(int modeleId, GenerationVariantes g)
    {
        var m = await db.Articles.Include(x => x.Attributs).FirstOrDefaultAsync(x => x.Id == modeleId)
                ?? throw new ErreurMetier("Article introuvable.");
        if (m.ModeleId != null) throw new ErreurMetier("Une variante ne peut pas avoir elle-même des variantes.");
        if (!m.EstModele && await db.Mouvements.AnyAsync(x => x.ArticleId == m.Id))
            throw new ErreurMetier("Cet article a déjà du stock : créez un nouvel article modèle pour gérer des variantes.");
        var choisis = g.Attributs.Where(x => x.ValeurIds.Count > 0).ToList();
        if (choisis.Count == 0) throw new ErreurMetier("Choisissez au moins une valeur d'attribut.");

        var attrIds = choisis.Select(x => x.AttributId).ToList();
        var attributs = await db.Attributs.Include(x => x.Valeurs).Where(x => attrIds.Contains(x.Id)).ToListAsync();
        var valeurs = attributs.SelectMany(x => x.Valeurs).ToDictionary(v => v.Id);
        var ordre = attributs.OrderBy(a => a.Ordre).Select(a => a.Id).ToList();

        m.EstModele = true;
        foreach (var aid in attrIds.Where(aid => m.Attributs.All(x => x.AttributId != aid)))
            m.Attributs.Add(new ArticleAttribut { ArticleId = m.Id, AttributId = aid });

        var existantes = await db.Articles.Include(x => x.ValeursVariante).Where(x => x.ModeleId == m.Id).ToListAsync();
        var signatures = existantes.Select(v => string.Join("|", v.ValeursVariante.OrderBy(x => x.AttributId).Select(x => x.AttributValeurId))).ToHashSet();

        var combos = StockCalculs.Combinaisons(choisis.OrderBy(c => ordre.IndexOf(c.AttributId))
            .Select(c => (c.AttributId, (IReadOnlyList<int>)c.ValeurIds.Where(valeurs.ContainsKey).ToList())).ToList());
        var crees = new List<Article>();
        foreach (var combo in combos)
        {
            var sig = string.Join("|", combo.OrderBy(x => x.AttributId).Select(x => x.ValeurId));
            if (!signatures.Add(sig)) continue;
            var code = m.Code + g.Separateur + string.Join(g.Separateur, combo.Select(c => valeurs[c.ValeurId].Code));
            if (await db.Articles.AnyAsync(x => x.Code == code)) code += g.Separateur + (existantes.Count + crees.Count + 1);
            var v = new Article
            {
                Code = code,
                Designation = $"{m.Designation} {string.Join(" ", combo.Select(c => valeurs[c.ValeurId].Libelle))}",
                ModeleId = m.Id,
                ValeursVariante = combo.Select(c => new ArticleVarianteValeur { AttributId = c.AttributId, AttributValeurId = c.ValeurId }).ToList()
            };
            CopierCaracteristiques(m, v);
            db.Articles.Add(v);
            crees.Add(v);
        }
        await db.SaveChangesAsync();
        return crees;
    }

    static void CopierCaracteristiques(Article m, Article v)
    {
        v.Type = m.Type; v.FamilleId = m.FamilleId; v.UniteId = m.UniteId; v.TauxTvaId = m.TauxTvaId; v.Marque = m.Marque;
        v.Description = m.Description; v.GereStock = m.GereStock; v.Suivi = m.Suivi; v.GereExpiration = m.GereExpiration;
        v.DelaiAlerteExpirationJours = m.DelaiAlerteExpirationJours; v.Valorisation = m.Valorisation; v.ModePrix = m.ModePrix;
        v.PrixVenteHt = m.PrixVenteHt; v.PrixAchatHt = m.PrixAchatHt; v.TauxMarge = m.TauxMarge; v.PrixVenteMinHt = m.PrixVenteMinHt;
        v.FournisseurPrincipalId = m.FournisseurPrincipalId; v.DelaiApproJours = m.DelaiApproJours;
        v.QuantiteMinCommande = m.QuantiteMinCommande; v.MultipleCommande = m.MultipleCommande;
        v.StockMin = m.StockMin; v.StockMax = m.StockMax; v.Usage = m.Usage;
        if (v.CoutMoyen == 0) v.CoutMoyen = m.PrixAchatHt;
    }

    /// <summary>Recopie les caractéristiques du modèle sur toutes ses variantes (prix, TVA, famille, marge…), sauf suivi si déjà mouvementé.</summary>
    public async Task<int> PropagerModele(int modeleId)
    {
        var m = await db.Articles.FindAsync(modeleId) ?? throw new ErreurMetier("Article introuvable.");
        var vars = await db.Articles.Where(x => x.ModeleId == modeleId).ToListAsync();
        foreach (var v in vars)
        {
            var suivi = v.Suivi; var stock = v.GereStock; var exp = v.GereExpiration;
            CopierCaracteristiques(m, v);
            if (await db.Mouvements.AnyAsync(x => x.ArticleId == v.Id)) { v.Suivi = suivi; v.GereStock = stock; v.GereExpiration = exp; }
        }
        await db.SaveChangesAsync();
        return vars.Count;
    }
}

/// <summary>Image d'article : data URL PNG, JPEG ou WebP (réduite par l'écran avant l'envoi), 1 Mo au plus une fois décodée.</summary>
public static class ImageArticle
{
    public const int TailleMax = 1_000_000;
    static readonly string[] Types = ["image/png", "image/jpeg", "image/webp"];

    public static string? Valider(string? image)
    {
        if (string.IsNullOrWhiteSpace(image)) return null;
        if (Lire(image) is not { } img) throw new ErreurMetier("Image invalide : choisissez un fichier PNG, JPEG ou WebP.");
        if (img.Octets.Length > TailleMax) throw new ErreurMetier("Image trop volumineuse (1 Mo maximum).");
        return image;
    }

    /// <summary>Type et contenu d'une data URL d'image, ou null si elle n'est pas valide.</summary>
    public static (string Type, byte[] Octets)? Lire(string image)
    {
        var m = System.Text.RegularExpressions.Regex.Match(image, @"^data:(image/[a-z]+);base64,([A-Za-z0-9+/=\s]+)$");
        if (!m.Success || !Types.Contains(m.Groups[1].Value)) return null;
        try { return (m.Groups[1].Value, Convert.FromBase64String(m.Groups[2].Value)); }
        catch (FormatException) { return null; }
    }
}
