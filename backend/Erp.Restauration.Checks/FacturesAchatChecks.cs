using System.Net;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Factures fournisseur : remise en brouillon, modification, revalidation (même numéro), suppression.</summary>
public static class FacturesAchatChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        int fournisseur, mode;
        await using (var db = api.Db())
        {
            var t = new Tier { Code = "FRS-FA-CHK", RaisonSociale = "Fournisseur factures", EstFournisseur = true, Actif = true };
            db.Tiers.Add(t);
            await db.SaveChangesAsync();
            fournisseur = t.Id;
            mode = await db.ModesPaiement.OrderBy(m => m.Id).Select(m => m.Id).FirstAsync();
        }
        var n = 0;
        object Saisie(decimal prix) => new
        {
            estAvoir = false, fournisseurId = fournisseur, numeroFournisseur = $"F-CHK-{++n}", date = DateOnly.FromDateTime(DateTime.Today),
            remiseGlobalePct = 0m, appliquerTimbre = false, ajusterCouts = false,
            lignes = new[] { new { designation = "Prestation de contrôle", quantite = 1m, prixUnitaireHt = prix, remisePct = 0m, tauxTvaValeur = 19m } },
        };
        async Task<int> Validee(decimal prix)
        {
            var id = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/factures", Saisie(prix))).RequireSuccess().GetProperty("id").GetInt32();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{id}/valider")).RequireSuccess();
            return id;
        }
        async Task<FactureAchat> Lire(int id) { await using var db = api.Db(); return await db.FacturesAchat.AsNoTracking().Include(f => f.Echeances).SingleAsync(f => f.Id == id); }

        await suite.Check("Factures fournisseur / remise en brouillon, modification et revalidation avec le même numéro", async () =>
        {
            var id = await Validee(100m);
            var numero = (await Lire(id)).Numero;
            CheckSuite.True(!(await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/factures/{id}", Saisie(150m))).Ok, "Facture validée modifiée sans remise en brouillon");
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{id}/brouillon")).RequireSuccess();
            CheckSuite.Equal(StatutFactureAchat.Brouillon, (await Lire(id)).Statut, "Statut");
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/achats/factures/{id}", Saisie(150m))).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{id}/valider")).RequireSuccess();
            var f = await Lire(id);
            CheckSuite.Equal(numero, f.Numero, "Numéro après revalidation");
            CheckSuite.Equal(150m, f.TotalHt, "Total HT modifié");
            CheckSuite.Equal(1, f.Echeances.Count, "Échéancier");
            CheckSuite.Equal(f.TotalTtc, f.Echeances[0].Montant, "Échéance recalculée");
        });

        await suite.Check("Factures fournisseur / suppression d'une facture validée (via brouillon) et d'une facture annulée", async () =>
        {
            var id = await Validee(80m);
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/factures/{id}")).Status, "Suppression directe d'une facture validée");
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{id}/brouillon")).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/factures/{id}")).RequireSuccess();
            var annulee = await Validee(60m);
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{annulee}/annuler")).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/achats/factures/{annulee}")).RequireSuccess();
            await using var db = api.Db();
            CheckSuite.True(!await db.FacturesAchat.AnyAsync(f => f.Id == id || f.Id == annulee), "Factures toujours présentes");
        });

        await suite.Check("Factures fournisseur / une facture réglée ne se remet pas en brouillon", async () =>
        {
            var id = await Validee(40m);
            var ttc = (await Lire(id)).TotalTtc;
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/paiements", new
            {
                fournisseurId = fournisseur, date = DateOnly.FromDateTime(DateTime.Today), modePaiementId = mode, montantBrut = ttc, sansRetenue = true,
                imputations = new[] { new { factureId = id, montantBrut = ttc } },
            })).RequireSuccess();
            var refus = await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{id}/brouillon");
            CheckSuite.Equal(HttpStatusCode.BadRequest, refus.Status, refus.Raw);
            CheckSuite.True(refus.Body.GetProperty("message").GetString()!.Contains("réglée"), refus.Raw);
        });
    }
}
