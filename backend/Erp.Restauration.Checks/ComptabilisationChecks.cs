using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>
/// Comptabilisation automatique par lots : chaque appel tient dans son budget de temps (pas de 504 derrière un proxy),
/// les appels simultanés ne créent ni erreur ni doublon, et toutes les pièces finissent comptabilisées une seule fois.
/// </summary>
public static class ComptabilisationChecks
{
    static readonly DateOnly Du = new(2020, 1, 1), Au = new(2020, 12, 31);
    const int NbFactures = 120;

    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        List<int> ids = [];
        bool active;
        await using (var db = api.Db())
        {
            active = await db.Parametres.Select(p => p.ComptabiliteActive).FirstAsync();
            await db.Parametres.ExecuteUpdateAsync(x => x.SetProperty(p => p.ComptabiliteActive, true));
            if (!await db.ExercicesComptables.AnyAsync(e => e.Debut <= Du && e.Fin >= Au))
                db.ExercicesComptables.Add(new ExerciceComptable { Code = "2020", Debut = Du, Fin = Au, Statut = StatutExercice.Ouvert });
            var client = new Tier { Code = "COMPTA-LOTS", RaisonSociale = "Client comptabilisation", EstClient = true };
            db.Tiers.Add(client);
            await db.SaveChangesAsync();
            var docs = Enumerable.Range(1, NbFactures).Select(i => new Document
            {
                Type = TypeDocument.Facture, Statut = StatutDocument.Valide, Numero = $"FT-LOT-{i:0000}", TierId = client.Id,
                Date = Du.AddDays(i % 300), TotalBrutHt = 100 + i, TotalHt = 100 + i, TotalTtc = 100 + i, AppliquerTimbre = false,
            }).ToList();
            db.Documents.AddRange(docs);
            await db.SaveChangesAsync();
            ids = docs.Select(d => d.Id).ToList();
        }
        var periode = new { du = Du, au = Au, sources = new[] { "ventes" } };

        try
        {
            await suite.Check("Comptabilisation / deux appels simultanés : ni erreur ni doublon", async () =>
            {
                var appels = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                    ApiResponse.Send(api.Admin, HttpMethod.Post, "/comptabilite/comptabiliser", new { periode.du, periode.au, periode.sources, dureeMaxSecondes = 1 })));
                foreach (var r in appels) CheckSuite.True(r.Ok, $"{(int)r.Status} {r.Raw}");
            });

            await suite.Check("Comptabilisation / lots courts jusqu'au bout, chaque pièce une seule fois", async () =>
            {
                for (var i = 0; i < 200; i++)
                {
                    var debut = DateTime.UtcNow;
                    var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/comptabilite/comptabiliser", new { periode.du, periode.au, periode.sources, dureeMaxSecondes = 1 })).RequireSuccess();
                    CheckSuite.True(DateTime.UtcNow - debut < TimeSpan.FromSeconds(30), "Un lot a dépassé 30 s : un proxy aurait répondu 504");
                    CheckSuite.True(r.GetProperty("erreurs").GetArrayLength() == 0, r.GetRawText());
                    if (!r.GetProperty("restantes").GetBoolean() && !(r.TryGetProperty("enCours", out var ec) && ec.GetBoolean())) break;
                }
                await using var db = api.Db();
                var cles = ids.Select(id => $"FV:{id}").ToList();
                var n = await db.Ecritures.CountAsync(e => e.CleSource != null && cles.Contains(e.CleSource));
                CheckSuite.True(n == NbFactures, $"{n} écritures pour {NbFactures} factures");
                var reste = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/comptabilite/a-comptabiliser?du={Du:yyyy-MM-dd}&au={Au:yyyy-MM-dd}")).RequireSuccess();
                CheckSuite.True(reste.GetProperty("ventes").GetInt32() == 0, reste.GetRawText());
            });

            await suite.Check("Comptabilisation / valider tous les brouillards filtrés, par lots", async () =>
            {
                var filtre = new { du = Du, au = Au, journal = "VT", q = "FT-LOT", dureeMaxSecondes = 1 };
                var liste = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/comptabilite/ecritures?du={Du:yyyy-MM-dd}&au={Au:yyyy-MM-dd}&journal=VT&q=FT-LOT")).RequireSuccess();
                CheckSuite.True(liste.GetProperty("brouillards").GetInt32() == NbFactures, liste.GetProperty("brouillards").ToString());
                var validees = 0;
                for (var i = 0; i < 100; i++)
                {
                    var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/comptabilite/ecritures/valider-tout", filtre)).RequireSuccess();
                    if (r.TryGetProperty("enCours", out var ec) && ec.GetBoolean()) continue;
                    validees += r.GetProperty("validees").GetInt32();
                    if (r.GetProperty("restantes").GetInt32() == 0) break;
                }
                CheckSuite.True(validees == NbFactures, $"{validees} validées sur {NbFactures}");
                await using var db = api.Db();
                var cles = ids.Select(id => $"FV:{id}").ToList();
                var nums = await db.Ecritures.Where(e => e.CleSource != null && cles.Contains(e.CleSource)).Select(e => new { e.Statut, e.Numero }).ToListAsync();
                CheckSuite.True(nums.All(x => x.Statut == StatutEcriture.Validee && x.Numero != null), "écriture non validée ou sans numéro");
                CheckSuite.True(nums.Select(x => x.Numero).Distinct().Count() == NbFactures, "numéros définitifs en double");
            });
        }
        finally
        {
            await using var db = api.Db();
            await db.Parametres.ExecuteUpdateAsync(x => x.SetProperty(p => p.ComptabiliteActive, active));
        }
    }
}
