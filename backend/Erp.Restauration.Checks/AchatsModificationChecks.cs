using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Bons de commande et réceptions : modification et suppression après validation.</summary>
public static class AchatsModificationChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        int fournisseur, autre, depot, a1, a2;
        await using (var db = api.Db())
        {
            var f = new Tier { Code = "FRS-BC-CHK", RaisonSociale = "Fournisseur BC", EstFournisseur = true, Actif = true };
            var g = new Tier { Code = "FRS-BC-CHK2", RaisonSociale = "Autre fournisseur BC", EstFournisseur = true, Actif = true };
            db.Tiers.AddRange(f, g);
            await db.SaveChangesAsync();
            fournisseur = f.Id; autre = g.Id;
            depot = await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => d.Id).FirstAsync();
            var arts = await db.Articles.Where(a => a.Actif && a.Type == TypeArticle.Article && a.GereStock && !a.EstModele && a.Suivi == TypeSuivi.Aucun
                                                    && a.Usage != UsageArticle.Vente).OrderBy(a => a.Id).Select(a => a.Id).Take(2).ToListAsync();
            a1 = arts[0]; a2 = arts[1];
        }
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        object Bc(int fourn, params object[] lignes) => new { fournisseurId = fourn, depotId = depot, date = aujourdhui, lignes };
        async Task<JsonElement> Lire(int id) => (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/achats/commandes/{id}")).RequireSuccess().GetProperty("commande");
        async Task<int> BcValide()
        {
            var id = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/commandes", Bc(fournisseur,
                new { articleId = a1, quantite = 10m, prixUnitaireHt = 5m, remisePct = 0m },
                new { articleId = a2, quantite = 4m, prixUnitaireHt = 3m, remisePct = 0m }))).RequireSuccess().GetProperty("id").GetInt32();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/commandes/{id}/statut", new { statut = "Valide" })).RequireSuccess();
            return id;
        }
        async Task<int> Recevoir(int bc, decimal quantite)
        {
            var c = await Lire(bc);
            var l1 = c.GetProperty("lignes").EnumerateArray().First(l => l.GetProperty("articleId").GetInt32() == a1).GetProperty("id").GetInt32();
            return (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/receptions", new
            {
                bonCommandeId = bc, fournisseurId = fournisseur, depotId = depot, date = aujourdhui,
                lignes = new[] { new { articleId = a1, ligneBonCommandeId = l1, quantite, coutUnitaire = 5m } },
            })).RequireSuccess().GetProperty("id").GetInt32();
        }
        object[] LignesDe(JsonElement c, Func<int, decimal> quantite) => c.GetProperty("lignes").EnumerateArray().Select(l => (object)new
        {
            id = l.GetProperty("id").GetInt32(), articleId = l.GetProperty("articleId").GetInt32(), quantite = quantite(l.GetProperty("articleId").GetInt32()),
            prixUnitaireHt = l.GetProperty("prixUnitaireHt").GetDecimal(), remisePct = 0m,
        }).ToArray();

        await suite.Check("Bons de commande / modification d'un bon reçu en partie (quantités reçues protégées)", async () =>
        {
            var bc = await BcValide();
            await Recevoir(bc, 6m);
            var c = await Lire(bc);
            CheckSuite.Equal("PartiellementRecu", c.GetProperty("statut").GetString(), "Statut après réception partielle");
            var trop = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/commandes/{bc}", Bc(fournisseur, LignesDe(c, a => a == a1 ? 5m : 4m)));
            CheckSuite.Equal(HttpStatusCode.BadRequest, trop.Status, $"Quantité sous la quantité reçue : {trop.Raw}");
            var sansLigneRecue = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/commandes/{bc}", Bc(fournisseur, LignesDe(c, _ => 4m).Skip(1).ToArray()));
            CheckSuite.Equal(HttpStatusCode.BadRequest, sansLigneRecue.Status, $"Ligne reçue supprimée : {sansLigneRecue.Raw}");
            var changeFourn = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/commandes/{bc}", Bc(autre, LignesDe(c, a => a == a1 ? 10m : 4m)));
            CheckSuite.Equal(HttpStatusCode.BadRequest, changeFourn.Status, $"Fournisseur changé après réception : {changeFourn.Raw}");
            // Quantité ramenée à la quantité reçue, ligne non reçue retirée, nouvelle ligne ajoutée
            var lignes = LignesDe(c, a => a == a1 ? 6m : 0m).Take(1).Append(new { articleId = a2, quantite = 2m, prixUnitaireHt = 3.5m, remisePct = 0m }).ToArray();
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/commandes/{bc}", Bc(fournisseur, lignes))).RequireSuccess();
            c = await Lire(bc);
            CheckSuite.Equal(2, c.GetProperty("lignes").GetArrayLength(), "Lignes");
            CheckSuite.Equal("PartiellementRecu", c.GetProperty("statut").GetString(), "Statut");
            var l1 = c.GetProperty("lignes").EnumerateArray().First(l => l.GetProperty("articleId").GetInt32() == a1 && l.GetProperty("quantiteRecue").GetDecimal() > 0);
            CheckSuite.Equal(6m, l1.GetProperty("quantiteRecue").GetDecimal(), "Quantité reçue conservée");
            CheckSuite.True(c.GetProperty("numero").GetString() is { Length: > 0 }, "Numéro conservé");
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/commandes/{bc}")).Status, "Suppression d'un bon reçu");
        });

        await suite.Check("Bons de commande / suppression d'un bon validé sans réception", async () =>
        {
            var bc = await BcValide();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/commandes/{bc}")).RequireSuccess();
            await using var db = api.Db();
            CheckSuite.True(!await db.BonsCommande.AnyAsync(b => b.Id == bc), "Bon de commande toujours présent");
        });

        await suite.Check("Réceptions / une réception facturée ne se supprime pas, le message nomme la facture", async () =>
        {
            var bc = await BcValide();
            var rec = await Recevoir(bc, 2m);
            var fa = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/factures/depuis-receptions", new { receptionIds = new[] { rec } })).RequireSuccess().GetProperty("id").GetInt32();
            var refus = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/receptions/{rec}");
            CheckSuite.Equal(HttpStatusCode.BadRequest, refus.Status, refus.Raw);
            CheckSuite.True(refus.Body.GetProperty("message").GetString()!.Contains("brouillon"), refus.Raw);
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/factures/{fa}")).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/receptions/{rec}")).RequireSuccess();
        });
    }
}
