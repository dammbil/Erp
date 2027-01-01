using System.Net;
using System.Text.Json;
using Erp.Restauration.Checks;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

/// <summary>Étude de prix (ouvrages, déboursé, prix de vente), budget repris de l'étude, pointages et coût / marge à terminaison.</summary>
internal static class EtudeChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        var today = Fixtures.Today;
        static string D(DateOnly d) => Fixtures.Date(d);
        var code = "QA" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await Check("price study: work item breakdown, dry cost, selling price and bid line", async () =>
        {
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/btp/ouvrages",
                new { code, designation = "Sans composant", unite = "m2", coefficientVente = 1.2m, composants = Array.Empty<object>() }));
            var o = await f.Post("/btp/ouvrages", new
            {
                code, designation = "Dallage béton QA", unite = "m2", coefficientVente = 1.25m, famille = "Gros œuvre",
                composants = new object[]
                {
                    new { nature = "Materiau", designation = "Béton B25", unite = "m3", quantite = 0.35m, coutUnitaireHt = 180 },
                    new { nature = "MainOeuvre", designation = "Maçon", unite = "h", quantite = 1.5m, coutUnitaireHt = 12 },
                    new { nature = "Materiel", designation = "Bétonnière", unite = "h", quantite = 0.2m, coutUnitaireHt = 40 },
                },
            });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/btp/ouvrages",
                new { code, designation = "Doublon", unite = "m2", coefficientVente = 1.2m, composants = new object[] { new { nature = "Frais", designation = "x", quantite = 1, coutUnitaireHt = 1 } } }));
            var liste = await f.Get($"/btp/ouvrages?q={code}");
            var ouvrage = liste.EnumerateArray().Single(x => x.GetProperty("code").GetString() == code);
            Equal(89m, ouvrage.GetProperty("debourseSecHt").GetDecimal());
            Equal(111.25m, ouvrage.GetProperty("prixVenteHt").GetDecimal());

            var p = await f.RunningProject("Étude QA"); var id = Id(p); var route = $"/btp/chantiers/{id}";
            var lot = await f.Post(route + "/lots", Fixtures.LotPayload("GO", 100, 0));
            await f.Post(route + "/postes/depuis-ouvrage", new { ouvrageId = Id(o), quantite = 100, lotId = Id(lot) });
            var marche = await f.Get(route + "/marche");
            var poste = marche.GetProperty("postes")[0];
            Equal(111.25m, poste.GetProperty("prixUnitaireHt").GetDecimal());
            Equal(89m, poste.GetProperty("debourseUnitaireHt").GetDecimal());
            Equal(11125m, poste.GetProperty("montantHt").GetDecimal());

            // Budget repris de l'étude : 100 × 89 = 8 900
            await f.Post(route + "/budget/depuis-etude", new { version = Version(await f.Detail(id)) });
            var b = await f.Get(route + "/budget");
            Equal(8900m, b.GetProperty("budgetHt").GetDecimal());
            Equal(8900m, b.GetProperty("etudeHt").GetDecimal());
            Equal(2225m, b.GetProperty("margePrevueHt").GetDecimal());

            // Pointages : brouillon hors coût, validé dans le réalisé ; 24 h par jour au plus ; annulation motivée
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/pointages",
                new { type = "MainOeuvre", date = D(today), heures = 25, coutHoraireHt = 10, ressource = "Équipe QA" }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/pointages",
                new { type = "MainOeuvre", date = D(today.AddDays(1)), heures = 8, coutHoraireHt = 10, ressource = "Équipe QA" }));
            var mo = await f.Post(route + "/pointages", new { type = "MainOeuvre", date = D(today), heures = 8, coutHoraireHt = 12.5m, ressource = "Équipe QA", lotId = Id(lot) });
            var engin = await f.Post(route + "/pointages", new { type = "Materiel", date = D(today), heures = 4, coutHoraireHt = 50, ressource = "Pelle QA", lotId = Id(lot) });
            Equal(0m, (await f.Get(route + "/budget")).GetProperty("realiseHt").GetDecimal());
            await f.Post(route + $"/pointages/{Id(mo)}/valider", new { version = Version(mo) + 0 });
            var pts = await f.Get(route + "/pointages");
            var en = pts.GetProperty("pointages").EnumerateArray().Single(x => Id(x) == Id(engin));
            await f.Post(route + $"/pointages/{Id(engin)}/valider", new { version = Version(en) });
            b = await f.Get(route + "/budget");
            Equal(300m, b.GetProperty("realiseHt").GetDecimal());
            var ligne = b.GetProperty("lignes")[0];
            Equal(100m, ligne.GetProperty("mainOeuvreHt").GetDecimal());
            Equal(200m, ligne.GetProperty("materielHt").GetDecimal());
            Equal(8m, ligne.GetProperty("heuresMainOeuvre").GetDecimal());
            var s = (await f.Detail(id)).GetProperty("synthese");
            Equal(300m, s.GetProperty("coutReelHt").GetDecimal());
            Equal(100m, s.GetProperty("coutMainOeuvreHt").GetDecimal());

            // Avancement 10 % : RAF = 8 010, coût à terminaison = 8 310, marge à terminaison = 11 125 − 8 310
            var lotDetail = (await f.Detail(id)).GetProperty("lots")[0];
            await f.Put(route + $"/lots/{Id(lot)}", new { code = "GO", libelle = "Lot gros œuvre QA", budgetHt = 8900, avancementPct = 10, version = Version(lotDetail) });
            b = await f.Get(route + "/budget");
            Equal(8310m, b.GetProperty("coutTerminaisonHt").GetDecimal());
            Equal(2815m, b.GetProperty("margeTerminaisonHt").GetDecimal());

            // Pointage validé : plus modifiable ; annulation motivée le retire du réalisé
            pts = await f.Get(route + "/pointages");
            var moV = pts.GetProperty("pointages").EnumerateArray().Single(x => Id(x) == Id(mo));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + $"/pointages/{Id(mo)}",
                new { type = "MainOeuvre", date = D(today), heures = 2, coutHoraireHt = 1, ressource = "x", version = Version(moV) }));
            await f.Post(route + $"/pointages/{Id(mo)}/annuler", new { version = Version(moV), motif = "Erreur QA" });
            Equal(200m, (await f.Get(route + "/budget")).GetProperty("realiseHt").GetDecimal());

            // Ouvrage utilisé : désactivé au lieu d'être supprimé
            var del = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/btp/ouvrages/{Id(o)}");
            True(del.RequireSuccess().GetProperty("desactive").GetBoolean(), "used work item should be deactivated");
            True(!(await f.Get($"/btp/ouvrages?q={code}")).EnumerateArray().Any(), "inactive work item still listed");
        });

        await Check("time-tracking resources propose a loaded hourly cost", async () =>
        {
            var p = await f.RunningProject("Ressources QA"); var id = Id(p);
            var r = await f.Get($"/btp/chantiers/{id}/pointages/ressources");
            True(r.TryGetProperty("employes", out _) && r.TryGetProperty("engins", out _), "resources payload");
            True(r.GetProperty("heuresHebdomadaires").GetDecimal() > 0, "weekly hours");
        });
    }
}
