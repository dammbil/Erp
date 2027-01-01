using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>
/// Assistant IA : chaque outil des modules complémentaires (commandes clients, livraisons, inventaires, transferts, retenues,
/// ordres de paiement, comptabilité, situations BTP, tiers bloqués, articles inactifs) est reconnu sans IA et s'exécute sur la base.
/// </summary>
public static class AssistantModulesChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        (bool Assistant, bool Compta, bool Btp, bool Tej) avant;
        await using (var db = api.Db())
        {
            avant = await db.Parametres.Select(p => new ValueTuple<bool, bool, bool, bool>(p.AssistantActive, p.ComptabiliteActive, p.BtpActive, p.TejActif)).FirstAsync();
            await db.Parametres.ExecuteUpdateAsync(x => x.SetProperty(p => p.AssistantActive, true).SetProperty(p => p.ComptabiliteActive, true)
                .SetProperty(p => p.BtpActive, true).SetProperty(p => p.TejActif, true));
        }
        try
        {
            foreach (var (question, outil) in new[]
            {
                ("Quelles commandes clients sont à livrer ?", "commandes_clients"),
                ("Quels bons de livraison ne sont pas encore facturés ?", "livraisons"),
                ("Quels inventaires sont en cours ?", "inventaires"),
                ("Quelles demandes de transfert sont à traiter ?", "demandes_transfert"),
                ("Total des retenues à la source de ce mois ?", "retenues_source"),
                ("Quels ordres de paiement sont à payer ?", "ordres_paiement"),
                ("Combien d'écritures sont en brouillard ?", "compta_a_valider"),
                ("Balance générale de cette année", "balance_comptable"),
                ("Solde du compte comptable 512", "solde_compte"),
                ("Quels comptes auxiliaires ne sont pas soldés ?", "comptes_auxiliaires"),
                ("Quelles situations de travaux sont à facturer ?", "situations_btp"),
                ("Quels clients sont bloqués ?", "tiers_bloques"),
                ("Quels articles sont inactifs ?", "articles_inactifs"),
            })
                await suite.Check($"Assistant / « {question} »", async () =>
                {
                    var r = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/assistant/question", new { question, langue = "fr" });
                    CheckSuite.True(r.Ok, $"{(int)r.Status} {r.Raw}\n{api.Sortie()}");
                    var rep = r.Body.GetProperty("reponse");
                    CheckSuite.True(rep.GetProperty("outil").GetString() == outil, $"outil {rep.GetProperty("outil")} au lieu de {outil} : {rep.GetProperty("reponse")}");
                    CheckSuite.True(!string.IsNullOrWhiteSpace(rep.GetProperty("reponse").GetString()), "réponse vide");
                });

            await suite.Check("Assistant / réponse en anglais pour un nouvel outil", async () =>
            {
                var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/assistant/question", new { question = "Which customers are blocked?", langue = "en" })).RequireSuccess();
                var rep = r.GetProperty("reponse");
                CheckSuite.True(rep.GetProperty("outil").GetString() == "tiers_bloques", rep.ToString());
                CheckSuite.True(rep.GetProperty("titre").GetString() == "Blocked and inactive parties", rep.GetProperty("titre").ToString());
            });
        }
        finally
        {
            await using var db = api.Db();
            await db.Parametres.ExecuteUpdateAsync(x => x.SetProperty(p => p.AssistantActive, avant.Assistant).SetProperty(p => p.ComptabiliteActive, avant.Compta)
                .SetProperty(p => p.BtpActive, avant.Btp).SetProperty(p => p.TejActif, avant.Tej));
        }
    }
}
