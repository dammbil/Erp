using System.Text.Json;
using Erp.Core.Domain;

namespace Erp.Restauration.Checks;

/// <summary>Historique des salaires : modification (date d'effet, type, montant) et suppression de toute ligne, y compris la première.</summary>
public static class SalairesChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        int employe;
        await using (var db = api.Db())
        {
            var e = new Employe { Matricule = "SAL-001", Nom = "Salaire", Prenom = "Test", DateEmbauche = new DateOnly(2025, 1, 1), SalaireBase = 1000, TypeSalaire = "Mensuel" };
            db.Employes.Add(e);
            await db.SaveChangesAsync();
            employe = e.Id;
        }
        async Task<JsonElement[]> Historique()
        {
            var r = await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/rh/employes/{employe}/salaires");
            CheckSuite.True(r.Ok, r.Raw);
            return r.Body.EnumerateArray().ToArray();
        }
        async Task<decimal> SalaireFiche()
        {
            await using var db = api.Db();
            return (await db.Employes.FindAsync(employe))!.SalaireBase;
        }
        object Saisie(decimal salaire, string date, string type = "Mensuel") => new { salaireBase = salaire, typeSalaire = type, tauxHoraire = 0, dateEffet = date, motif = "Contrôle", rappel = false };

        await suite.Check("Salaires / un changement ajouté se modifie (date d'effet, type, montant)", async () =>
        {
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/rh/employes/{employe}/salaires", Saisie(1200, "2025-06-01"))).RequireSuccess();
            var h = await Historique();
            CheckSuite.True(h.Length == 2, $"2 lignes attendues : {h.Length}");
            var id = h[0].GetProperty("id").GetInt32();
            var r = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/rh/salaires/{id}", Saisie(45, "2025-07-01", "Journalier"));
            CheckSuite.True(r.Ok, r.Raw);
            h = await Historique();
            CheckSuite.True(h[0].GetProperty("dateEffet").GetString() == "2025-07-01", h[0].ToString());
            CheckSuite.True(h[0].GetProperty("typeSalaire").GetString() == "Journalier" && h[0].GetProperty("salaireBase").GetDecimal() == 45, h[0].ToString());
            CheckSuite.True(await SalaireFiche() == 45, "La fiche ne reprend pas le salaire le plus récent");
        });

        await suite.Check("Salaires / la date d'une autre ligne est refusée", async () =>
        {
            var h = await Historique();
            var r = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/rh/salaires/{h[0].GetProperty("id").GetInt32()}", Saisie(1300, h[1].GetProperty("dateEffet").GetString()!));
            CheckSuite.True((int)r.Status == 400, r.Raw);
        });

        await suite.Check("Salaires / le salaire d'embauche se modifie puis se supprime s'il reste une ligne", async () =>
        {
            var h = await Historique();
            var premier = h[^1].GetProperty("id").GetInt32();
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/rh/salaires/{premier}", Saisie(1100, "2025-01-01"))).RequireSuccess();
            CheckSuite.True((await Historique())[^1].GetProperty("salaireBase").GetDecimal() == 1100, "Montant d'embauche non modifié");
            var r = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/rh/salaires/{premier}");
            CheckSuite.True(r.Ok, r.Raw);
            h = await Historique();
            CheckSuite.True(h.Length == 1, $"1 ligne attendue : {h.Length}");
            var seule = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/rh/salaires/{h[0].GetProperty("id").GetInt32()}");
            CheckSuite.True((int)seule.Status == 400, $"La dernière ligne ne doit pas se supprimer : {seule.Raw}");
        });
    }
}
