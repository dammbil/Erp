using System.Net;
using System.Text.Json;
using Erp.Restauration.Checks;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

/// <summary>Planning ordonnancé (dépendances, chemin critique, recalage) et sous-traitance (contrat, situations → dépense, annulation).</summary>
internal static class SousTraitanceChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        var today = Fixtures.Today;
        static string D(DateOnly d) => Fixtures.Date(d);

        await Check("task dependencies: loops refused, critical path, rescheduling", async () =>
        {
            var p = await f.RunningProject("Planning QA"); var id = Id(p); var route = $"/btp/chantiers/{id}";
            var debut = today.AddDays(-7);
            async Task<int> Tache(string nom, int j, int duree) => Id(await f.Post(route + "/taches", new { libelle = nom, dateDebut = D(debut.AddDays(j)), dateFin = D(debut.AddDays(j + duree - 1)), statut = "AFaire", avancementPct = 0 }));
            var a = await Tache("Terrassement QA", 0, 3); var b = await Tache("Fondations QA", 0, 2); var c = await Tache("Réseaux QA", 0, 1);
            await f.Post(route + "/dependances", new { predecesseurId = a, successeurId = b, type = "FinDebut", decalageJours = 1 });
            await f.Post(route + "/dependances", new { predecesseurId = a, successeurId = c, type = "FinDebut", decalageJours = 0 });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/dependances", new { predecesseurId = b, successeurId = a, type = "FinDebut" }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/dependances", new { predecesseurId = a, successeurId = a, type = "FinDebut" }));
            var o = await f.Get(route + "/ordonnancement");
            JsonElement T(JsonElement x, int tid) => x.GetProperty("taches").EnumerateArray().Single(t => Id(t) == tid);
            Equal(D(debut.AddDays(4)), T(o, b).GetProperty("debutTot").GetString());
            True(T(o, a).GetProperty("critique").GetBoolean() && T(o, b).GetProperty("critique").GetBoolean(), "A and B critical");
            Equal(2, T(o, c).GetProperty("margeJours").GetInt32());
            True(T(o, b).GetProperty("decalee").GetBoolean(), "B pushed by dependency");

            await f.Post(route + "/planning/recaler", new { version = Version(await f.Detail(id)) });
            var tb = (await f.Detail(id)).GetProperty("taches").EnumerateArray().Single(t => Id(t) == b);
            Equal(D(debut.AddDays(4)), tb.GetProperty("dateDebut").GetString());
            Equal(D(debut.AddDays(5)), tb.GetProperty("dateFin").GetString());
            o = await f.Get(route + "/ordonnancement");
            Equal(0, o.GetProperty("decalees").GetInt32());
            var lien = T(o, c).GetProperty("predecesseurs")[0];
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/dependances/{Id(lien)}")).RequireSuccess();
            Equal(0, T(await f.Get(route + "/ordonnancement"), c).GetProperty("predecesseurs").GetArrayLength());
        });

        await Check("subcontract: situations create subcontracting expenses, last one cancellable", async () =>
        {
            var p = await f.RunningProject("Sous-traitance QA"); var id = Id(p); var route = $"/btp/chantiers/{id}";
            var lot = await f.Post(route + "/lots", Fixtures.LotPayload("ST", 20000, 0));
            var k = await f.Post(route + "/sous-traitance", new { sousTraitantId = f.Supplier, objet = "Étanchéité QA", montantHt = 10000, dateSignature = D(today.AddDays(-5)), lotId = Id(lot), retenueGarantiePct = 10 });
            var kr = route + $"/sous-traitance/{Id(k)}";
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, kr + "/situations", new { date = D(today), avancementCumulePct = 30 }));
            await f.Post(kr + "/etat", new { statut = "Actif", version = Version(k) });
            var s1 = await f.Post(kr + "/situations", new { date = D(today.AddDays(-1)), avancementCumulePct = 30 });
            Equal(3000m, s1.GetProperty("periodeHt").GetDecimal()); Equal(2700m, s1.GetProperty("netHt").GetDecimal());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, kr + "/situations", new { date = D(today), avancementCumulePct = 50 }));
            var v1 = await f.Post(kr + $"/situations/{Id(s1)}/valider", new { version = Version(s1) });
            var s2 = await f.Post(kr + "/situations", new { date = D(today), avancementCumulePct = 75 });
            Equal(4500m, s2.GetProperty("periodeHt").GetDecimal());
            await f.Post(kr + $"/situations/{Id(s2)}/valider", new { version = Version(s2) });

            var st = await f.Get(route + "/sous-traitance");
            var contrat = st.GetProperty("contrats")[0];
            Equal(7500m, contrat.GetProperty("cumulHt").GetDecimal()); Equal(2500m, contrat.GetProperty("resteHt").GetDecimal()); Equal(750m, contrat.GetProperty("retenuesHt").GetDecimal());
            var b = await f.Get(route + "/budget");
            Equal(7500m, b.GetProperty("lignes")[0].GetProperty("sousTraitanceHt").GetDecimal());
            var depenses = (await f.Detail(id)).GetProperty("depenses").EnumerateArray().Where(d => d.GetProperty("categorie").GetString() == "SousTraitance").ToList();
            Equal(2, depenses.Count);

            // La dépense générée ne s'annule pas directement ; la 1re situation non plus (ce n'est pas la dernière)
            var dep1 = depenses.Single(d => Id(d) == v1.GetProperty("depenseId").GetInt32());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/depenses/{Id(dep1)}/annuler", new { version = Version(dep1), motif = "QA" }));
            var sits = contrat.GetProperty("situations");
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, kr + $"/situations/{Id(sits[0])}/annuler", new { version = Version(sits[0]), motif = "QA" }));
            await f.Post(kr + $"/situations/{Id(sits[1])}/annuler", new { version = Version(sits[1]), motif = "Erreur d'avancement QA" });
            Equal(3000m, (await f.Get(route + "/budget")).GetProperty("lignes")[0].GetProperty("sousTraitanceHt").GetDecimal());

            // Montant du contrat jamais inférieur au situé ; résiliation motivée
            var kk = (await f.Get(route + "/sous-traitance")).GetProperty("contrats")[0];
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, kr, new { sousTraitantId = f.Supplier, objet = "Étanchéité QA", montantHt = 2000, dateSignature = D(today.AddDays(-5)), lotId = Id(lot), retenueGarantiePct = 10, version = Version(kk) }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, kr + "/etat", new { statut = "Resilie", version = Version(kk) }));
            await f.Post(kr + "/etat", new { statut = "Resilie", version = Version(kk), motif = "Défaillance QA" });
            Equal("Resilie", (await f.Get(route + "/sous-traitance")).GetProperty("contrats")[0].GetProperty("statut").GetString());
        });

        await Check("attachments: measurement lines, validation cap, cumulative quantities, photo library", async () =>
        {
            var p = await f.RunningProject("Métrés QA"); var id = Id(p); var route = $"/btp/chantiers/{id}";
            await f.Post(route + "/postes", new { numero = "2.1", designation = "Béton poteaux QA", unite = "m3", quantiteMarche = 20, prixUnitaireHt = 300 });
            var poste = Id((await f.Get(route + "/marche")).GetProperty("postes")[0]);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/attachements",
                new { date = D(today), objet = "Vide QA", lignes = Array.Empty<object>() }));
            var a1 = await f.Post(route + "/attachements", new
            {
                date = D(today.AddDays(-2)), objet = "Poteaux RDC QA", signePar = "MOE QA",
                lignes = new object[]
                {
                    new { posteId = poste, localisation = "Axe A", nombre = 4, longueur = 3, largeur = 0.3m, hauteur = 3 },   // 10,8
                    new { posteId = poste, localisation = "Réservation", nombre = -1, longueur = 0.5m, largeur = 0.3m, hauteur = 2 }, // −0,3
                },
            });
            var liste = await f.Get(route + "/attachements");
            Equal(10.5m, liste[0].GetProperty("lignes").EnumerateArray().Sum(l => l.GetProperty("quantite").GetDecimal()));
            Equal(0, (await f.Get(route + "/attachements/cumuls")).EnumerateObject().Count());
            await f.Post(route + $"/attachements/{Id(a1)}/valider", new { version = Version(a1) });
            Equal(10.5m, (await f.Get(route + "/attachements/cumuls")).GetProperty(poste.ToString()).GetDecimal());
            Equal(0, (await f.Get(route + $"/attachements/cumuls?au={D(today.AddDays(-3))}")).EnumerateObject().Count());

            // Dépassement de la quantité du marché refusé à la validation
            var a2 = await f.Post(route + "/attachements", new { date = D(today), objet = "Poteaux R+1 QA", lignes = new object[] { new { posteId = poste, nombre = 12 } } });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/attachements/{Id(a2)}/valider", new { version = Version(a2) }));
            await f.Post(route + $"/attachements/{Id(a2)}/annuler", new { version = Version(a2), motif = "Métré erroné QA" });

            // Poste avec métré : suppression refusée
            var pm = (await f.Get(route + "/marche")).GetProperty("postes")[0];
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/postes/{poste}?version={Version(pm)}"));
            True((await f.Get(route + "/photos")).ValueKind == JsonValueKind.Array, "photo library");
        });
    }
}
