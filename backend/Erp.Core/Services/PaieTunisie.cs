using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Élément soumis au calcul : gain (positif, ou négatif pour une retenue d'absence) ou retenue sur le net.</summary>
public record ElementCalcul(string Code, string Libelle, TypeRubrique Type, decimal Montant, bool SoumisCnss, bool SoumisIrpp, bool Exceptionnelle = false,
    decimal? Base = null, decimal? Taux = null, decimal? Quantite = null, int? PretId = null, int Ordre = 100, int? CessionId = null, int? SanctionId = null);

/// <summary>Enfant à charge pour les déductions : étudiant non boursier, handicapé.</summary>
public record EnfantCalcul(bool EtudiantNonBoursier = false, bool Handicape = false);

/// <summary>Situation fiscale et sociale de l'employé pour le mois.</summary>
public record SituationPaie(bool ChefDeFamille, IReadOnlyList<EnfantCalcul> Enfants, int ParentsACharge = 0, string? TypeContrat = null,
    decimal TauxAccidentTravail = 0m, bool ExonereIrpp = false, decimal ExonerationsSupplementaires = 0m);

public record ResultatPaie(decimal Brut, decimal BaseCnss, decimal CnssSalarie, decimal BrutImposable, decimal FraisProfessionnels, decimal Deductions,
    decimal NetImposable, decimal NetImposableAnnuel, decimal Irpp, decimal Css, decimal AutresRetenues, decimal NetAPayer, decimal CnssPatronal,
    decimal AccidentTravail, decimal Tfp, decimal Foprolos, decimal CoutEmployeur, decimal Arrondi);

/// <summary>
/// Paie tunisienne : CNSS salariale et patronale (régime général), revenu imposable, frais professionnels (10 % plafonnés),
/// déductions pour charges de famille, IRPP par annualisation et barème progressif, CSS, primes exceptionnelles imposées
/// sans annualisation (méthode différentielle), TFP, FOPROLOS, accident du travail et coût employeur.
/// </summary>
public static class PaieTunisie
{
    static decimal A3(decimal v) => Montant.A3(v);

    public static List<(decimal Seuil, decimal Taux)> Bareme(string? s)
    {
        var l = (s ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split(':'))
            .Where(x => x.Length == 2 && decimal.TryParse(x[0].Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _)
                                      && decimal.TryParse(x[1].Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _))
            .Select(x => (decimal.Parse(x[0].Trim(), System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(x[1].Trim(), System.Globalization.CultureInfo.InvariantCulture)))
            .OrderBy(x => x.Item1).ToList();
        if (l.Count == 0 || l[0].Item1 != 0) l.Insert(0, (0, 0));
        return l;
    }

    /// <summary>Impôt annuel selon le barème progressif (tranches marginales).</summary>
    public static decimal ImpotAnnuel(decimal revenu, IReadOnlyList<(decimal Seuil, decimal Taux)> bareme)
    {
        if (revenu <= 0) return 0;
        decimal impot = 0;
        for (var i = 0; i < bareme.Count; i++)
        {
            var de = bareme[i].Seuil;
            var a = i + 1 < bareme.Count ? bareme[i + 1].Seuil : decimal.MaxValue;
            if (revenu <= de) break;
            impot += (Math.Min(revenu, a) - de) * bareme[i].Taux / 100m;
        }
        return impot;
    }

    /// <summary>Déductions annuelles pour charges de famille (chef de famille, enfants dans la limite de 4, étudiants, handicapés).</summary>
    public static decimal DeductionsFamille(ParametresPaie p, SituationPaie s, decimal revenuNetAnnuel)
    {
        decimal d = s.ChefDeFamille ? p.DeductionChefFamille : 0;
        var rang = 0;
        foreach (var e in s.Enfants)
        {
            if (e.Handicape) { d += p.DeductionHandicape; continue; }   // quel que soit le rang
            if (rang >= p.NbEnfantsMax) continue;
            rang++;
            d += e.EtudiantNonBoursier ? p.DeductionEtudiant : p.DeductionEnfant;
        }
        if (s.ParentsACharge > 0)
            d += s.ParentsACharge * Math.Min(p.PlafondDeductionParent, Math.Max(0, revenuNetAnnuel) * p.TauxDeductionParent / 100m);
        return d;
    }

    static bool Dans(string? liste, string? contrat) =>
        contrat != null && (liste ?? "").Split(',', ';', ' ').Any(x => x.Trim().Equals(contrat, StringComparison.OrdinalIgnoreCase));

    /// <summary>Calcule un bulletin mensuel.</summary>
    public static ResultatPaie Calculer(ParametresPaie p, SituationPaie s, IReadOnlyList<ElementCalcul> elements)
    {
        var gains = elements.Where(e => e.Type == TypeRubrique.Gain).ToList();
        var brut = A3(gains.Sum(e => e.Montant));
        var sansCnss = Dans(p.ContratsSansCnss, s.TypeContrat);
        var sansPatronale = sansCnss || Dans(p.ContratsSansCnssPatronale, s.TypeContrat);
        var sansTaxes = Dans(p.ContratsSansTaxes, s.TypeContrat);
        var tauxSal = sansCnss ? 0 : (p.TauxCnssSalarie + p.TauxPerteEmploiSalarie) / 100m;

        var baseCnss = Math.Max(0, A3(gains.Where(e => e.SoumisCnss).Sum(e => e.Montant)));
        var cnss = A3(baseCnss * tauxSal);
        // CNSS répartie entre la part régulière et la part exceptionnelle soumises
        var cnssExc = A3(Math.Max(0, gains.Where(e => e.SoumisCnss && e.Exceptionnelle).Sum(e => e.Montant)) * tauxSal);
        var cnssReg = cnss - cnssExc;

        var impReg = gains.Where(e => e.SoumisIrpp && !e.Exceptionnelle).Sum(e => e.Montant) - cnssReg;
        var impExc = gains.Where(e => e.SoumisIrpp && e.Exceptionnelle).Sum(e => e.Montant) - cnssExc;
        impReg = Math.Max(0, impReg); impExc = Math.Max(0, impExc);
        var brutImposable = A3(impReg + impExc);

        var bareme = Bareme(p.BaremeIrpp);
        // Revenu annuel régulier, puis avec la prime exceptionnelle
        var annuelReg = impReg * 12m;
        var annuelTot = annuelReg + impExc;
        decimal Frais(decimal r) => Math.Min(p.PlafondFraisProfessionnels, r * p.TauxFraisProfessionnels / 100m);
        decimal NetAnnuel(decimal r) => Math.Max(0, r - Frais(r) - DeductionsFamille(p, s, r - Frais(r)));
        var netReg = NetAnnuel(annuelReg);
        var netTot = NetAnnuel(annuelTot);

        decimal irpp = 0, css = 0;
        if (!s.ExonereIrpp)
        {
            irpp = ImpotAnnuel(netReg, bareme) / 12m + (ImpotAnnuel(netTot, bareme) - ImpotAnnuel(netReg, bareme));
            decimal Css(decimal n) => n > p.SeuilExonerationAnnuel ? n * p.TauxCss / 100m : 0;
            css = Css(netReg) / 12m + (Css(netTot) - Css(netReg));
        }
        irpp = A3(irpp); css = A3(css);
        var frais = A3(Frais(annuelReg) / 12m + (Frais(annuelTot) - Frais(annuelReg)));
        var deductions = A3(DeductionsFamille(p, s, annuelReg - Frais(annuelReg)) / 12m);
        var netImposable = A3(Math.Max(0, brutImposable - frais - deductions));

        var retenues = A3(elements.Where(e => e.Type == TypeRubrique.Retenue).Sum(e => e.Montant));
        var net = brut - cnss - irpp - css - retenues;
        decimal arrondi = 0;
        if (p.ArrondiNet > 0)
        {
            var r = Math.Floor(net / p.ArrondiNet) * p.ArrondiNet;
            arrondi = A3(r - net); net = r;
        }
        net = A3(net);

        var patronal = sansPatronale ? 0 : A3(baseCnss * (p.TauxCnssPatronal + p.TauxPerteEmploiPatronal) / 100m);
        var at = sansPatronale ? 0 : A3(baseCnss * s.TauxAccidentTravail / 100m);
        var tfp = sansTaxes ? 0 : A3(Math.Max(0, brut) * p.TauxTfp / 100m);
        var foprolos = sansTaxes ? 0 : A3(Math.Max(0, brut) * p.TauxFoprolos / 100m);
        var cout = A3(brut + patronal + at + tfp + foprolos);
        return new ResultatPaie(brut, baseCnss, cnss, brutImposable, frais, deductions, netImposable, A3(netTot), irpp, css, retenues, net, patronal, at, tfp, foprolos, cout, arrondi);
    }

    /// <summary>
    /// Calcul inverse net → brut : salaire de base brut tel que le net à payer atteigne <paramref name="netCible"/>,
    /// les autres éléments (primes, indemnités non soumises, retenues) restant fixes. Recherche par dichotomie au millime.
    /// </summary>
    public static (decimal Base, ResultatPaie Resultat) BrutPourNet(ParametresPaie p, SituationPaie s, decimal netCible, IReadOnlyList<ElementCalcul> autres)
    {
        ResultatPaie R(decimal b) => MoteurPaie.Calculer(p, s, [new("SB", "Salaire de base", TypeRubrique.Gain, A3(b), true, true), .. autres]);
        decimal bas = 0, haut = Math.Max(1000m, netCible * 3m);
        while (R(haut).NetAPayer < netCible && haut < 100_000_000m) haut *= 2;
        for (var i = 0; i < 80 && haut - bas > 0.0005m; i++)
        {
            var m = (bas + haut) / 2;
            if (R(m).NetAPayer < netCible) bas = m; else haut = m;
        }
        // Plus petit brut au millime qui atteint le net demandé
        var b = A3(haut);
        while (b > 0.001m && R(b - 0.001m).NetAPayer >= netCible) b -= 0.001m;
        while (R(b).NetAPayer < netCible) b += 0.001m;
        return (b, R(b));
    }

    /// <summary>Taux horaire de référence d'un salaire mensuel (heures hebdomadaires × 52 / 12).</summary>
    public static decimal TauxHoraireMensuel(decimal salaireMensuel, decimal heuresHebdo) =>
        heuresHebdo <= 0 ? 0 : salaireMensuel / (heuresHebdo * 52m / 12m);
}
