using Erp.Core.Domain;
using Erp.Core.Services;
using Erp.Restauration.Checks;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

internal static class CoreChecks
{
    public static async Task Run(CheckSuite suite)
    {
        await suite.Check("Core / weighted progress, empty and zero budgets", () =>
        {
            Equal(70m, BtpCalculs.Avancement([new() { BudgetHt = 100, AvancementPct = 10 }, new() { BudgetHt = 300, AvancementPct = 90 }]));
            Equal(50m, BtpCalculs.Avancement([new() { AvancementPct = 0 }, new() { AvancementPct = 100 }]));
            Equal(0m, BtpCalculs.Avancement([]));
            Equal(.001m, BtpCalculs.Avancement([new() { BudgetHt = 1, AvancementPct = 0 }, new() { BudgetHt = 1, AvancementPct = .001m }]), "half millime rounds away from zero");
        });
        await suite.Check("Core / validated costs only, three-decimal budgets and margins", () =>
        {
            var result = BtpCalculs.Synthese(new() { MontantMarcheHt = 1000.001m },
                [new() { BudgetHt = 250.125m }, new() { BudgetHt = 500.375m }], [],
                [new() { Statut = StatutCoutChantier.Validee, MontantHt = 33.333m }, new() { Statut = StatutCoutChantier.Validee, MontantHt = 22.222m },
                    new() { Statut = StatutCoutChantier.Brouillon, MontantHt = 99999 }, new() { Statut = StatutCoutChantier.Annulee, MontantHt = 88888 }],
                [new() { Statut = StatutCoutChantier.Validee, CoutTotalHt = 10.112m }, new() { Statut = StatutCoutChantier.Brouillon, CoutTotalHt = 77777 }, new() { Statut = StatutCoutChantier.Annulee, CoutTotalHt = 66666 }],
                new(2026, 12, 1));
            Equal(750.5m, result.BudgetHt); Equal(55.555m, result.CoutDepensesHt); Equal(10.112m, result.CoutMateriauxHt);
            Equal(65.667m, result.CoutReelHt); Equal(684.833m, result.ResteBudgetHt);
            Equal(249.501m, result.MargePrevisionnelleHt); Equal(934.334m, result.MargeCouranteHt);
        });
        await suite.Check("Core / progress boundaries and task-state coherence", () =>
        {
            foreach (var amount in new[] { 0m, .001m, 99.999m, 100m }) BtpCalculs.VerifierAvancement(amount);
            foreach (var amount in new[] { -.001m, 100.001m, 5.0001m }) Throws<ErreurBtp>(() => BtpCalculs.VerifierAvancement(amount), "invalid progress");
            BtpCalculs.VerifierTache(StatutTacheChantier.AFaire, 0); BtpCalculs.VerifierTache(StatutTacheChantier.Terminee, 100);
            BtpCalculs.VerifierTache(StatutTacheChantier.Bloquee, 99.999m);
            foreach (var pair in new[] { (StatutTacheChantier.AFaire, 1m), (StatutTacheChantier.Terminee, 99.999m), (StatutTacheChantier.EnCours, 100m), (StatutTacheChantier.Bloquee, 100m), ((StatutTacheChantier)999, 0m) })
                Throws<ErreurBtp>(() => BtpCalculs.VerifierTache(pair.Item1, pair.Item2), "incoherent task");
        });
        await suite.Check("Core / lifecycle cannot skip planning or reopen terminal states", () =>
        {
            BtpCalculs.VerifierTransition(StatutChantier.Brouillon, StatutChantier.Planifie);
            BtpCalculs.VerifierTransition(StatutChantier.Planifie, StatutChantier.EnCours);
            BtpCalculs.VerifierTransition(StatutChantier.EnCours, StatutChantier.Suspendu);
            BtpCalculs.VerifierTransition(StatutChantier.Suspendu, StatutChantier.EnCours);
            BtpCalculs.VerifierTransition(StatutChantier.EnCours, StatutChantier.Termine);
            Throws<ErreurBtp>(() => BtpCalculs.VerifierTransition(StatutChantier.Brouillon, StatutChantier.EnCours), "skipped planning");
            foreach (var closed in new[] { StatutChantier.Termine, StatutChantier.Annule })
            {
                True(BtpCalculs.EstClos(closed), "terminal state must be closed");
                foreach (var target in Enum.GetValues<StatutChantier>())
                    Throws<ErreurBtp>(() => BtpCalculs.VerifierTransition(closed, target), "terminal project reopened");
            }
            Throws<ErreurBtp>(() => BtpCalculs.VerifierTransition(StatutChantier.EnCours, (StatutChantier)999), "undefined state");
        });
        await suite.Check("Core / overdue counts respect today, completion and closed projects", () =>
        {
            var today = new DateOnly(2026, 12, 1);
            TacheChantier[] tasks = [new() { DateFin = today.AddDays(-1), Statut = StatutTacheChantier.AFaire },
                new() { DateFin = today.AddDays(-1), Statut = StatutTacheChantier.Terminee },
                new() { DateFin = today, Statut = StatutTacheChantier.EnCours }, new() { DateFin = today.AddDays(1), Statut = StatutTacheChantier.Bloquee }];
            var result = BtpCalculs.Synthese(new() { Statut = StatutChantier.EnCours }, [], tasks, [], [], today);
            Equal(4, result.TachesTotal); Equal(1, result.TachesTerminees); Equal(1, result.TachesEnRetard);
            Equal(0, BtpCalculs.Synthese(new() { Statut = StatutChantier.Termine }, [], tasks, [], [], today).TachesEnRetard);
        });
    }
}
