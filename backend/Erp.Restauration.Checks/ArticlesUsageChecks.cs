using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Articles : usage (achat seulement / vente seulement) et image de la fiche.</summary>
public static class ArticlesUsageChecks
{
    // PNG 1 × 1 transparent
    const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    static async Task<int> CreerArticle(LocalApi api, string designation, string usage, string? image = null)
    {
        var r = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/articles", new
        {
            code = "", designation, type = "Article", usage, image, actif = true, gereStock = true, suivi = "Aucun", tauxTvaId = 0,
            valorisation = "Cmup", modePrix = "Fixe", prixVenteHt = 10m,
        });
        return r.RequireSuccess().GetProperty("id").GetInt32();
    }

    static async Task<bool> Propose(LocalApi api, int article, string usage)
    {
        var r = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles?q=USAGE-CHK&vue={usage}&usage={usage}&actif=true")).RequireSuccess();
        return r.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == article);
    }

    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        int client, fournisseur, depot;
        await using (var db = api.Db())
        {
            var c = new Tier { Code = "CLI-USAGE", RaisonSociale = "Client usage", EstClient = true, Actif = true };
            var f = new Tier { Code = "FRS-USAGE", RaisonSociale = "Fournisseur usage", EstFournisseur = true, Actif = true };
            db.Tiers.AddRange(c, f);
            await db.SaveChangesAsync();
            client = c.Id; fournisseur = f.Id;
            depot = await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => d.Id).FirstAsync();
        }

        await suite.Check("Articles / un article d'achat seulement n'est ni proposé ni accepté dans les ventes", async () =>
        {
            var achat = await CreerArticle(api, "USAGE-CHK achat seulement", "Achat");
            CheckSuite.True(!await Propose(api, achat, "vente"), "Proposé dans la recherche des ventes");
            CheckSuite.True(await Propose(api, achat, "achat"), "Absent de la recherche des achats");
            var devis = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/documents", new
            {
                type = "Devis", tierId = client, date = DateOnly.FromDateTime(DateTime.Today), remiseGlobalePct = 0m, appliquerTimbre = false,
                lignes = new[] { new { articleId = achat, designation = "Achat seulement", quantite = 1m, prixUnitaireHt = 10m, remisePct = 0m } },
            });
            CheckSuite.Equal(HttpStatusCode.BadRequest, devis.Status, $"Devis : {devis.Raw}");
            CheckSuite.True(devis.Raw.Contains("achat seulement"), devis.Raw);
            var bc = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/commandes", new
            {
                fournisseurId = fournisseur, depotId = depot, date = DateOnly.FromDateTime(DateTime.Today),
                lignes = new[] { new { articleId = achat, quantite = 1m, prixUnitaireHt = 5m, remisePct = 0m } },
            });
            CheckSuite.True(bc.Ok, $"Bon de commande refusé : {bc.Raw}");
        });

        await suite.Check("Articles / un article de vente seulement n'est ni proposé ni accepté dans les achats", async () =>
        {
            var vente = await CreerArticle(api, "USAGE-CHK vente seulement", "Vente");
            CheckSuite.True(!await Propose(api, vente, "achat"), "Proposé dans la recherche des achats");
            CheckSuite.True(await Propose(api, vente, "vente"), "Absent de la recherche des ventes");
            var bc = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/commandes", new
            {
                fournisseurId = fournisseur, depotId = depot, date = DateOnly.FromDateTime(DateTime.Today),
                lignes = new[] { new { articleId = vente, quantite = 1m, prixUnitaireHt = 5m, remisePct = 0m } },
            });
            CheckSuite.Equal(HttpStatusCode.BadRequest, bc.Status, $"Bon de commande : {bc.Raw}");
            CheckSuite.True(bc.Raw.Contains("vente seulement"), bc.Raw);
            var devis = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/documents", new
            {
                type = "Devis", tierId = client, date = DateOnly.FromDateTime(DateTime.Today), remiseGlobalePct = 0m, appliquerTimbre = false,
                lignes = new[] { new { articleId = vente, designation = "Vente seulement", quantite = 1m, prixUnitaireHt = 10m, remisePct = 0m } },
            });
            CheckSuite.True(devis.Ok, $"Devis refusé : {devis.Raw}");
        });

        await suite.Check("Articles / image de la fiche : enregistrée, servie, retirée ; fichier non image refusé", async () =>
        {
            var id = await CreerArticle(api, "USAGE-CHK image", "AchatVente", Png);
            using (var r = await api.Admin.GetAsync($"/api/articles/{id}/image"))
            {
                CheckSuite.Equal(HttpStatusCode.OK, r.StatusCode, "Lecture de l'image");
                CheckSuite.Equal("image/png", r.Content.Headers.ContentType?.MediaType, "Type de l'image");
            }
            var liste = (await ApiResponse.Send(api.Admin, HttpMethod.Get, "/articles?q=USAGE-CHK%20image")).RequireSuccess();
            var ligne = liste.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == id);
            CheckSuite.True(ligne.GetProperty("aImage").GetBoolean(), "Indicateur d'image absent de la liste");
            CheckSuite.True(!ligne.TryGetProperty("image", out _), "La liste ne doit pas transporter l'image");

            var fiche = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{id}")).RequireSuccess().GetProperty("article");
            var json = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(fiche.GetRawText())!;
            json["image"] = JsonSerializer.SerializeToElement("data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==");
            var refus = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/articles/{id}", json);
            CheckSuite.Equal(HttpStatusCode.BadRequest, refus.Status, $"Fichier non image : {refus.Raw}");
            json["image"] = JsonSerializer.SerializeToElement<string?>(null);
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/articles/{id}", json)).RequireSuccess();
            using var apres = await api.Admin.GetAsync($"/api/articles/{id}/image");
            CheckSuite.Equal(HttpStatusCode.NotFound, apres.StatusCode, "Image retirée");
        });
    }
}
