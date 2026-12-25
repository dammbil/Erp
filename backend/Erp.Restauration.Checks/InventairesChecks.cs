using System.Net;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Inventaires de stock : suppression possible tant que l'inventaire n'est pas validé.</summary>
public static class InventairesChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await suite.Check("Inventaires / suppression d'un inventaire non validé, refus après validation", async () =>
        {
            int depot;
            await using (var db = api.Db())
            {
                var d = new Depot { Code = "INV-CHK", Libelle = "Dépôt contrôle inventaire" };
                db.Depots.Add(d);
                await db.SaveChangesAsync();
                depot = d.Id;
            }
            async Task<int> Creer() => (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/inventaires", new { depotId = depot, libelle = "Contrôle" }))
                .RequireSuccess().GetProperty("id").GetInt32();

            var enComptage = await Creer();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/inventaires/{enComptage}")).RequireSuccess();
            await using (var db = api.Db())
            {
                CheckSuite.True(!await db.Inventaires.AnyAsync(i => i.Id == enComptage), "Inventaire en comptage toujours présent");
                CheckSuite.True(!await db.InventaireLignes.AnyAsync(l => l.InventaireId == enComptage), "Lignes de comptage toujours présentes");
            }

            var annule = await Creer();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/inventaires/{annule}/annuler")).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/inventaires/{annule}")).RequireSuccess();

            var valide = await Creer();
            var ligne = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/inventaires/{valide}")).RequireSuccess().GetProperty("lignes")[0];
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/inventaires/{valide}/comptage", new[]
            {
                new { id = ligne.GetProperty("id").GetInt32(), articleId = ligne.GetProperty("articleId").GetInt32(), quantiteComptee = ligne.GetProperty("quantiteTheorique").GetDecimal() },
            })).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/inventaires/{valide}/valider", new { nonComptesAZero = false })).RequireSuccess();
            var refus = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/inventaires/{valide}");
            CheckSuite.Equal(HttpStatusCode.BadRequest, refus.Status, $"Suppression d'un inventaire validé : {refus.Raw}");
            await using (var db = api.Db())
                CheckSuite.True(await db.Inventaires.AnyAsync(i => i.Id == valide), "Inventaire validé supprimé");
        });
    }
}
