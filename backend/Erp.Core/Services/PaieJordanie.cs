using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Choisit le moteur de paie selon la législation des paramètres (« JO » Jordanie, « TN » Tunisie).</summary>
public static class MoteurPaie
{
    public static bool Jordanie(ParametresPaie p) => !string.Equals(p.Pays, "TN", StringComparison.OrdinalIgnoreCase);

    public static ResultatPaie Calculer(ParametresPaie p, SituationPaie s, IReadOnlyList<ElementCalcul> elements) =>
        Jordanie(p) ? PaieJordanie.Calculer(p, s, elements) : PaieTunisie.Calculer(p, s, elements);

    public static (decimal Base, ResultatPaie Resultat) BrutPourNet(ParametresPaie p, SituationPaie s, decimal netCible, IReadOnlyList<ElementCalcul> autres) =>
        PaieTunisie.BrutPourNet(p, s, netCible, autres);
}

/// <summary>
/// Paie jordanienne (montants en JOD, 3 décimales = fils).
/// <list type="bullet">
/// <item>Sécurité sociale (SSC) sur les gains soumis, dans la limite du plafond mensuel : salarié 7,5 %, employeur 14,25 %
/// (dont 2 % accident du travail) ; un taux d'accident du travail propre à l'entreprise s'ajoute s'il est réglé.</item>
/// <item>Impôt sur le revenu (loi 38/2018) : revenu annualisé − exonération personnelle (9 000) − personnes à charge (9 000)
/// − exonérations supplémentaires sur justificatifs (3 000 au plus), barème 5 / 10 / 15 / 20 / 25 / 30 %.
/// Les cotisations SSC ne sont pas déduites (réglable).</item>
/// <item>Contribution nationale : 1 % du revenu imposable au-delà de 200 000 JOD par an.</item>
/// <item>Primes non mensuelles imposées par différence (sans annualisation), comme pour la retenue mensuelle de l'ISTD.</item>
/// </list>
/// Le résultat réutilise <see cref="ResultatPaie"/> : BaseCnss/CnssSalarie/CnssPatronal = SSC, Deductions = exonérations
/// mensualisées, Irpp = impôt sur le revenu, Css = contribution nationale, Tfp/Foprolos = 0.
/// </summary>
public static class PaieJordanie
{
    static decimal A3(decimal v) => Montant.A3(v);

    static bool Dans(string? liste, string? contrat) =>
        contrat != null && (liste ?? "").Split(',', ';', ' ').Any(x => x.Trim().Equals(contrat, StringComparison.OrdinalIgnoreCase));

    /// <summary>Exonérations annuelles : personnelle, personnes à charge (une fois), supplémentaires plafonnées.</summary>
    public static decimal Exonerations(ParametresPaie p, SituationPaie s)
    {
        var aCharge = s.ChefDeFamille || s.Enfants.Count > 0 || s.ParentsACharge > 0;
        return p.ExonerationPersonnelle + (aCharge ? p.ExonerationPersonnesACharge : 0)
            + Math.Clamp(s.ExonerationsSupplementaires, 0, p.PlafondExonerationsSupplementaires);
    }

    /// <summary>Impôt annuel et contribution nationale sur un revenu brut imposable annuel.</summary>
    public static (decimal Impot, decimal Contribution, decimal Imposable) ImpotAnnuel(ParametresPaie p, SituationPaie s, decimal revenuAnnuel)
    {
        var imposable = Math.Max(0, revenuAnnuel - Exonerations(p, s));
        var impot = PaieTunisie.ImpotAnnuel(imposable, PaieTunisie.Bareme(p.BaremeIrpp));
        var contribution = imposable > p.SeuilExonerationAnnuel ? (imposable - p.SeuilExonerationAnnuel) * p.TauxCss / 100m : 0;
        return (impot, contribution, imposable);
    }

    public static ResultatPaie Calculer(ParametresPaie p, SituationPaie s, IReadOnlyList<ElementCalcul> elements)
    {
        var gains = elements.Where(e => e.Type == TypeRubrique.Gain).ToList();
        var brut = A3(gains.Sum(e => e.Montant));
        var sansSsc = Dans(p.ContratsSansCnss, s.TypeContrat);
        var sansPatronale = sansSsc || Dans(p.ContratsSansCnssPatronale, s.TypeContrat);
        var sansTaxes = Dans(p.ContratsSansTaxes, s.TypeContrat);

        var soumis = Math.Max(0, gains.Where(e => e.SoumisCnss).Sum(e => e.Montant));
        var baseSsc = A3(p.PlafondCnssMensuel > 0 ? Math.Min(soumis, p.PlafondCnssMensuel) : soumis);
        var tauxSal = sansSsc ? 0 : (p.TauxCnssSalarie + p.TauxPerteEmploiSalarie) / 100m;
        var ssc = A3(baseSsc * tauxSal);
        // Part de la SSC portant sur les primes exceptionnelles (pour la déduction éventuelle du revenu imposable)
        var excSoumis = Math.Max(0, gains.Where(e => e.SoumisCnss && e.Exceptionnelle).Sum(e => e.Montant));
        var sscExc = soumis > 0 ? A3(ssc * excSoumis / soumis) : 0;
        var sscReg = ssc - sscExc;

        var impReg = gains.Where(e => e.SoumisIrpp && !e.Exceptionnelle).Sum(e => e.Montant);
        var impExc = gains.Where(e => e.SoumisIrpp && e.Exceptionnelle).Sum(e => e.Montant);
        if (p.DeduireCotisationsImposable) { impReg -= sscReg; impExc -= sscExc; }
        impReg = Math.Max(0, impReg); impExc = Math.Max(0, impExc);
        var brutImposable = A3(impReg + impExc);

        var annuelReg = impReg * 12m;
        var annuelTot = annuelReg + impExc;
        var reg = ImpotAnnuel(p, s, annuelReg);
        var tot = ImpotAnnuel(p, s, annuelTot);
        decimal impot = 0, contribution = 0;
        if (!s.ExonereIrpp)
        {
            impot = reg.Impot / 12m + (tot.Impot - reg.Impot);
            contribution = reg.Contribution / 12m + (tot.Contribution - reg.Contribution);
        }
        impot = A3(impot); contribution = A3(contribution);
        var exoMensuel = A3(Exonerations(p, s) / 12m);
        var netImposable = A3(Math.Max(0, brutImposable - exoMensuel));

        var retenues = A3(elements.Where(e => e.Type == TypeRubrique.Retenue).Sum(e => e.Montant));
        var net = brut - ssc - impot - contribution - retenues;
        decimal arrondi = 0;
        if (p.ArrondiNet > 0)
        {
            var r = Math.Floor(net / p.ArrondiNet) * p.ArrondiNet;
            arrondi = A3(r - net); net = r;
        }
        net = A3(net);

        var patronal = sansPatronale ? 0 : A3(baseSsc * (p.TauxCnssPatronal + p.TauxPerteEmploiPatronal) / 100m);
        var at = sansPatronale ? 0 : A3(baseSsc * s.TauxAccidentTravail / 100m);
        var tfp = sansTaxes ? 0 : A3(Math.Max(0, brut) * p.TauxTfp / 100m);
        var autre = sansTaxes ? 0 : A3(Math.Max(0, brut) * p.TauxFoprolos / 100m);
        var cout = A3(brut + patronal + at + tfp + autre);
        return new ResultatPaie(brut, baseSsc, ssc, brutImposable, 0, exoMensuel, netImposable, A3(tot.Imposable), impot, contribution,
            retenues, net, patronal, at, tfp, autre, cout, arrondi);
    }
}
