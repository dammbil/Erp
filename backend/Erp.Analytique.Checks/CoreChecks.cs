using Erp.Core.Domain;
using Erp.Core.Services;
using Erp.Restauration.Checks;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class CoreChecks
{
    public static async Task Run(CheckSuite suite)
    {
        await suite.Check("Core / a single millime is conserved across fractional shares", () =>
        {
            var parts = new[] { new PartAnalytique(1, 33.333m), new PartAnalytique(2, 33.333m), new PartAnalytique(3, 33.334m) };
            var result = AnalytiqueCalculs.Repartir(.001m, parts);
            Equal(.001m, result.Sum(x => x.Montant));
            True(result.All(x => x.Montant is 0 or .001m), "Distribution invented a fraction of a millime.");
            Equal(.001m, result.Single(x => x.CentreId == 3).Montant);
        });
        await suite.Check("Core / negative credits and their reversals conserve all millimes", () =>
        {
            var parts = new[] { new PartAnalytique(1, 25.125m), new PartAnalytique(2, 74.875m) };
            foreach (var amount in new[] { .001m, .009m, 123.456m, 9999999.999m })
            {
                var positive = AnalytiqueCalculs.Repartir(amount, parts);
                var negative = AnalytiqueCalculs.Repartir(-amount, parts);
                Equal(amount, positive.Sum(x => x.Montant)); Equal(-amount, negative.Sum(x => x.Montant));
                foreach (var line in positive) Equal(0m, line.Montant + negative.Single(x => x.CentreId == line.CentreId).Montant);
            }
        });
        await suite.Check("Core / tied remainders are stable regardless of input order", () =>
        {
            var a = AnalytiqueCalculs.Repartir(.001m, [new(2, 50), new(1, 50)]);
            var b = AnalytiqueCalculs.Repartir(.001m, [new(1, 50), new(2, 50)]);
            foreach (var line in a) Equal(line.Montant, b.Single(x => x.CentreId == line.CentreId).Montant);
            Equal(.001m, a.Single(x => x.CentreId == 1).Montant);
        });
        await suite.Check("Core / invalid percentages and duplicate centres are rejected", () =>
        {
            foreach (var parts in new PartAnalytique[][] {
                [], [new(1, 99.999m)], [new(1, 100.001m)], [new(1, 101), new(2, -1)],
                [new(1, 100), new(2, 0)], [new(1, 50), new(1, 50)], [new(0, 100)],
                [new(1, 50.0001m), new(2, 49.9999m)] })
                Throws<ErreurAnalytique>(() => AnalytiqueCalculs.Repartir(100, parts), "Invalid allocation");
        });
        await suite.Check("Core / source precision is validated rather than silently rounded", () =>
        {
            foreach (var amount in new[] { 0m, .0001m, -1.0001m, 1000000000000000m, decimal.MinValue, decimal.MaxValue })
                Throws<ErreurAnalytique>(() => AnalytiqueCalculs.VerifierMontant(amount), "Unsupported accounting amount");
            AnalytiqueCalculs.VerifierMontant(-123.456m);
            AnalytiqueCalculs.VerifierMontant(0, zeroAutorise: true, positifSeulement: true);
            Throws<ErreurAnalytique>(() => AnalytiqueCalculs.VerifierMontant(-.001m, positifSeulement: true), "Negative budget");
        });
        await suite.Check("Core / NC01 charge and product account classes are consistent", () =>
        {
            AnalytiqueCalculs.VerifierCompte("606", NatureAnalytique.Charge);
            AnalytiqueCalculs.VerifierCompte("709", NatureAnalytique.Produit);
            foreach (var account in new[] { "9", "401", "606x", "6;DROP", "7", "123456789" })
                Throws<ErreurAnalytique>(() => AnalytiqueCalculs.VerifierCompte(account, NatureAnalytique.Charge), "Invalid account");
            Throws<ErreurAnalytique>(() => AnalytiqueCalculs.VerifierCompte("706", NatureAnalytique.Charge), "Product in charge class");
            Throws<ErreurAnalytique>(() => AnalytiqueCalculs.VerifierCompte("606", NatureAnalytique.Produit), "Charge in product class");
        });
        await suite.Check("Core / CSV text cannot become a spreadsheet formula", () =>
        {
            foreach (var text in new[] { "=1+1", "+SUM(A1)", "-2+3", "@SUM(A1)", "\t=1+1", "  =1+1" })
                True(AnalytiqueCalculs.CelluleCsv(text).StartsWith("\"'"), "Formula-like cell lacks a literal prefix.");
            Equal("\"a;\"\"quoted\"\"\"", AnalytiqueCalculs.CelluleCsv("a;\"quoted\""));
            Equal("-123.456", AnalytiqueCalculs.MontantCsv(-123.456m));
        });
    }
}
