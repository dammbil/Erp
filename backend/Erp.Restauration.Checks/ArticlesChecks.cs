using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Fiche article › Approvisionnement : enregistrement des fournisseurs, comme l'écran l'envoie.</summary>
public static class ArticlesChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await suite.Check("Articles / les fournisseurs de la fiche article sont enregistrés", async () =>
        {
            int articleId, fournisseurId;
            await using (var db = api.Db())
            {
                articleId = await db.Articles.Where(a => a.Type == TypeArticle.Article && a.ModeleId == null).OrderBy(a => a.Id).Select(a => a.Id).FirstAsync();
                var t = new Tier { Code = "FRS-CHK", RaisonSociale = "Fournisseur de contrôle", EstFournisseur = true, Actif = true };
                db.Tiers.Add(t);
                await db.SaveChangesAsync();
                fournisseurId = t.Id;
            }
            var avant = await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{articleId}/fournisseurs");
            Console.WriteLine($"     GET avant : {(int)avant.Status} {avant.Raw}");
            // Corps envoyé par l'écran (Articles.tsx, FournisseursArticle)
            var envoi = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/articles/{articleId}/fournisseurs", new[]
            {
                new { fournisseurId, reference = "", prixAchatHt = 0, remisePct = 0, delaiJours = 0, quantiteMinimum = 0, favori = true },
            });
            Console.WriteLine($"     PUT : {(int)envoi.Status} {envoi.Raw}");
            CheckSuite.True(envoi.Ok, $"Enregistrement refusé : {(int)envoi.Status} {envoi.Raw}");
            var apres = await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{articleId}/fournisseurs");
            Console.WriteLine($"     GET après : {(int)apres.Status} {apres.Raw}");
            CheckSuite.True(apres.Ok && apres.Body.EnumerateArray().Any(x => x.GetProperty("fournisseurId").GetInt32() == fournisseurId), "Fournisseur absent après enregistrement");

            // Puis « Enregistrer » de la fiche (article rechargé tel que l'écran le renvoie)
            var fiche = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{articleId}")).RequireSuccess();
            var maj = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/articles/{articleId}", fiche.GetProperty("article"));
            Console.WriteLine($"     PUT fiche : {(int)maj.Status} {(maj.Ok ? "" : maj.Raw)}");
            var final = await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{articleId}/fournisseurs");
            Console.WriteLine($"     GET final : {(int)final.Status} {final.Raw}");
            CheckSuite.True(final.Ok && final.Body.EnumerateArray().Any(x => x.GetProperty("fournisseurId").GetInt32() == fournisseurId), "Fournisseur perdu après l'enregistrement de la fiche");
        });
    }
}
