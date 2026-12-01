using Erp.Core.Domain;
using Erp.Core.Services;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Restauration.Checks;

public static class CoreChecks
{
    public static async Task Run(CheckSuite suite)
    {
        await suite.Check("Core / a table remains occupied until checkout or cancellation", () =>
        {
            foreach (var status in Enum.GetValues<StatutCommandeRestauration>())
                Equal(status is not (StatutCommandeRestauration.Encaissee or StatutCommandeRestauration.Annulee), RestaurationCalculs.EstActive(status), status.ToString());
        });
        await suite.Check("Core / full order workflow rejects skipped, backward and terminal transitions", () => VerifyWorkflow(cuisine: false));
        await suite.Check("Core / kitchen can only start preparation and mark ready", () => VerifyWorkflow(cuisine: true));
        await suite.Check("Core / mixed 19% and 7% VAT totals agree to three decimals", () =>
        {
            var order = new CommandeRestauration { Lignes = [
                new() { Quantite = 2, PrixUnitaireTtc = 11.900m, TauxTva = 19 },
                new() { Quantite = 3, PrixUnitaireTtc = 5.350m, TauxTva = 7 } ] };
            RestaurationCalculs.Totaliser(order);
            Equal(35.000m, order.TotalHt, "HT"); Equal(4.850m, order.TotalTva, "VAT"); Equal(39.850m, order.TotalTtc, "TTC");
            Equal(order.TotalTtc, order.TotalHt + order.TotalTva, "amount reconciliation");
        });
        await suite.Check("Core / POS half-millime and fractional quantities retain ERP rounding", () =>
        {
            var order = new CommandeRestauration { Lignes = [new() { Quantite = 0.5m, PrixUnitaireTtc = 0.001m, TauxTva = 0 }] };
            RestaurationCalculs.Totaliser(order); Equal(0.001m, order.TotalTtc, "half millime away from zero");
            order.Lignes = [new() { Quantite = 3, PrixUnitaireTtc = 0.333m, TauxTva = 19 }];
            RestaurationCalculs.Totaliser(order); Equal(0.999m, order.TotalTtc); Equal(0.839m, order.TotalHt); Equal(0.160m, order.TotalTva);
        });
        await suite.Check("Core / invalid prices, quantities and VAT are rejected", () =>
        {
            foreach (var line in new LigneCommandeRestauration[] {
                new() { Quantite = 0, PrixUnitaireTtc = 1 }, new() { Quantite = -1, PrixUnitaireTtc = 1 },
                new() { Quantite = 1, PrixUnitaireTtc = -1 }, new() { Quantite = 1, PrixUnitaireTtc = 1, TauxTva = -1 },
                new() { Quantite = 1, PrixUnitaireTtc = 1, TauxTva = 101 } })
                Throws<ErreurRestauration>(() => RestaurationCalculs.Totaliser(new() { Lignes = [line] }), "invalid line");
        });
        await suite.Check("Core / recipes scale yield and losses without confusing percentages", () =>
        {
            Equal(11m, RestaurationCalculs.BesoinComposant(100, 20, 2, 10), "100 servings, yield 20, ingredient 2, loss 10%");
            Equal(0.055m, RestaurationCalculs.BesoinComposant(1, 20, 1, 10), "fractional batch");
            Equal(0m, RestaurationCalculs.BesoinComposant(0, 20, 2, 10), "no demand");
            Equal(0.001m, RestaurationCalculs.BesoinComposant(1, 2, 0.001m, 0), "half millime ERP rounding");
        });
        await suite.Check("Core / invalid recipe yields and losses are rejected", () =>
        {
            foreach (var x in new[] { (-1m, 1m, 1m, 0m), (1m, 0m, 1m, 0m), (1m, 1m, -1m, 0m), (1m, 1m, 1m, -1m), (1m, 1m, 1m, 101m) })
                Throws<ErreurRestauration>(() => RestaurationCalculs.BesoinComposant(x.Item1, x.Item2, x.Item3, x.Item4), "invalid recipe");
        });
    }

    static void VerifyWorkflow(bool cuisine)
    {
        var allowed = new HashSet<(StatutCommandeRestauration, StatutCommandeRestauration)> {
            (StatutCommandeRestauration.Envoyee, StatutCommandeRestauration.EnPreparation),
            (StatutCommandeRestauration.EnPreparation, StatutCommandeRestauration.Prete) };
        if (!cuisine)
        {
            allowed.Add((StatutCommandeRestauration.Brouillon, StatutCommandeRestauration.Envoyee));
            allowed.Add((StatutCommandeRestauration.Prete, StatutCommandeRestauration.Servie));
        }
        foreach (var from in Enum.GetValues<StatutCommandeRestauration>())
            foreach (var to in Enum.GetValues<StatutCommandeRestauration>())
                if (allowed.Contains((from, to))) RestaurationCalculs.VerifierTransition(from, to, cuisine);
                else Throws<ErreurRestauration>(() => RestaurationCalculs.VerifierTransition(from, to, cuisine), $"{from} to {to}");
    }
}
