using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>
/// Paie : période mensuelle, calcul des bulletins depuis le contrat, la présence (absences, heures sup.), les éléments fixes
/// et variables et les prêts, validation, paiement et clôture ; états (livre de paie, CNSS trimestrielle, retenues à la source,
/// virements, récapitulatif annuel).
/// </summary>
public class PaieService(ErpDbContext db, PresenceService presence)
{
    public async Task VerifierActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.PaieActive || !p.RhActive) throw new ErreurMetier("Le module Paie est désactivé (Administration › Modules).");
    }

    public async Task<ParametresPaie> Parametres() => await db.ParametresPaie.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresPaie();

    public async Task<PeriodePaie> Periode(int annee, int mois, bool creer)
    {
        if (mois is < 1 or > 12 || annee is < 2000 or > 2100) throw new ErreurMetier("Période invalide.");
        var p = await db.PeriodesPaie.FirstOrDefaultAsync(x => x.Annee == annee && x.Mois == mois);
        if (p == null && creer)
        {
            p = new PeriodePaie { Annee = annee, Mois = mois, DatePaiement = new DateOnly(annee, mois, 1).AddMonths(1).AddDays(-1) };
            db.PeriodesPaie.Add(p);
            await db.SaveChangesAsync();
        }
        return p ?? throw new ErreurMetier("Période de paie introuvable.");
    }

    static void Ouverte(PeriodePaie p)
    {
        if (p.Statut == StatutPeriodePaie.Cloturee) throw new ErreurMetier($"La paie de {p.Mois:00}/{p.Annee} est clôturée.");
    }

    /// <summary>Calcule (ou recalcule) les bulletins en brouillon de la période ; les bulletins validés ne bougent pas.</summary>
    public async Task<int> Calculer(int annee, int mois, IReadOnlyCollection<int>? employeIds, string login)
    {
        await VerifierActif();
        var periode = await Periode(annee, mois, true);
        Ouverte(periode);
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var q = db.Employes.AsNoTracking().Include(e => e.Service).Include(e => e.Fonction)
            .Where(e => e.DateEmbauche <= au && (e.DateSortie == null || e.DateSortie >= du));
        if (employeIds != null) q = q.Where(e => employeIds.Contains(e.Id));
        var employes = await q.ToListAsync();
        if (employes.Count == 0) return 0;
        var ids = employes.Select(e => e.Id).ToList();

        // Présence du mois (calculée jusqu'à aujourd'hui si besoin)
        var auj = DateOnly.FromDateTime(DateTime.Today);
        if (du <= auj) { try { await presence.Calculer(du, au < auj ? au : auj, ids); } catch (ErreurMetier) { } }
        var jours = (await db.PresencesJour.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && x.Date >= du && x.Date <= au).ToListAsync())
            .GroupBy(x => x.EmployeId).ToDictionary(g => g.Key, g => g.ToList());

        var p = await Parametres();
        var rh = await presence.Parametres();
        var types = await db.TypesAbsence.AsNoTracking().ToDictionaryAsync(t => t.Id);
        var rubriques = await db.RubriquesPaie.AsNoTracking().ToDictionaryAsync(r => r.Id);
        var fixes = await db.ElementsFixesPaie.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && (x.Du == null || x.Du <= au) && (x.Au == null || x.Au >= du)).ToListAsync();
        var variables = await db.ElementsVariablesPaie.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && x.Annee == annee && x.Mois == mois).ToListAsync();
        var cle = annee * 100 + mois;
        var prets = await db.PretsSalaries.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && !x.Solde && x.DebutRetenue <= cle).ToListAsync();
        var pretIds = prets.Select(x => x.Id).ToList();
        var remboursements = await db.LignesBulletin.AsNoTracking()
            .Where(l => l.PretSalarieId != null && pretIds.Contains(l.PretSalarieId.Value)
                && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide && (b.Annee * 100 + b.Mois) != cle))
            .GroupBy(l => l.PretSalarieId!.Value).Select(g => new { Id = g.Key, Total = g.Sum(x => x.Retenue) }).ToDictionaryAsync(x => x.Id, x => x.Total);
        var contrats = await db.ContratsTravail.AsNoTracking().Where(c => ids.Contains(c.EmployeId) && c.Statut != StatutContrat.Brouillon && c.DateDebut <= au
                && (c.DateFin == null || c.DateFin >= du)).ToListAsync();
        var ayants = await db.AyantsDroit.AsNoTracking().Where(a => ids.Contains(a.EmployeId) && a.ACharge).ToListAsync();
        var existants = await db.BulletinsPaie.Include(b => b.Lignes).Where(b => b.Annee == annee && b.Mois == mois && ids.Contains(b.EmployeId)).ToDictionaryAsync(b => b.EmployeId);

        var n = 0;
        foreach (var e in employes)
        {
            existants.TryGetValue(e.Id, out var b);
            if (b?.Statut == StatutBulletin.Valide) continue;
            var contrat = contrats.Where(c => c.EmployeId == e.Id).OrderByDescending(c => c.DateDebut).FirstOrDefault();
            var heuresHebdo = contrat?.HeuresHebdomadaires is > 0 ? contrat.HeuresHebdomadaires : rh.HeuresHebdomadaires;
            var mesJours = jours.GetValueOrDefault(e.Id) ?? [];
            var elements = new List<ElementCalcul>();
            var t = ConstruireElements(e, contrat, heuresHebdo, du, au, mesJours, types, p, rh, rubriques,
                fixes.Where(x => x.EmployeId == e.Id).ToList(), variables.Where(x => x.EmployeId == e.Id).ToList(), elements);
            foreach (var pr in prets.Where(x => x.EmployeId == e.Id))
            {
                var reste = pr.Montant - remboursements.GetValueOrDefault(pr.Id);
                var r = Montant.A3(Math.Min(pr.Mensualite, reste));
                if (r > 0)
                    elements.Add(new(pr.Type == TypePret.Avance ? "AVANCE" : "PRET", $"{(pr.Type == TypePret.Avance ? "Avance sur salaire" : "Remboursement de prêt")} du {pr.Date:dd/MM/yyyy} (reste {reste - r:0.000})",
                        TypeRubrique.Retenue, r, false, false, PretId: pr.Id, Ordre: 850));
            }
            var mesAyants = ayants.Where(a => a.EmployeId == e.Id).ToList();
            var enfants = mesAyants.Any(a => a.Lien == "Enfant")
                // Enfant de moins de 20 ans, étudiant de moins de 25 ans (non boursier : déduction majorée), handicapé quel que soit l'âge
                ? mesAyants.Where(a => a.Lien == "Enfant" && (a.Handicape || a.DateNaissance == null || Age(a.DateNaissance, au) < 20 || (a.Scolarise && Age(a.DateNaissance, au) < 25)))
                    .Select(a => new EnfantCalcul(a.Scolarise && Age(a.DateNaissance, au) >= 20, a.Handicape)).ToList()
                : Enumerable.Range(0, Math.Max(0, e.EnfantsACharge)).Select(_ => new EnfantCalcul()).ToList();
            var parents = mesAyants.Count(a => a.Lien == "Parent");
            var chef = e.ChefDeFamille || (e.SituationFamiliale == SituationFamiliale.Marie && e.Sexe == Sexe.Homme);
            var res = PaieTunisie.Calculer(p, new SituationPaie(chef, enfants, parents, contrat?.Type.ToString(), rh.TauxAccidentTravail), elements);

            if (b == null)
            {
                b = new BulletinPaie { PeriodePaieId = periode.Id, Annee = annee, Mois = mois, EmployeId = e.Id, Numero = $"BP{annee}{mois:00}-{e.Matricule}" };
                db.BulletinsPaie.Add(b);
            }
            else db.LignesBulletin.RemoveRange(b.Lignes);
            b.Matricule = e.Matricule; b.NomComplet = e.NomComplet; b.Cin = e.Cin; b.NumeroCnss = e.NumeroCnss; b.Service = e.Service?.Libelle; b.Fonction = e.Fonction?.Libelle;
            b.Categorie = contrat?.Categorie ?? e.Categorie; b.Echelon = contrat?.Echelon ?? e.Echelon; b.TypeContrat = contrat?.Type.ToString();
            b.SituationFamiliale = e.SituationFamiliale.ToString(); b.EnfantsACharge = enfants.Count; b.ChefDeFamille = chef; b.DateEmbauche = e.DateAnciennete ?? e.DateEmbauche;
            b.TypeSalaire = e.TypeSalaire; b.SalaireBase = e.SalaireBase; b.TauxHoraire = t.TauxHoraire; b.HeuresHebdomadaires = heuresHebdo;
            b.ModePaiement = e.ModePaiementSalaire; b.Rib = e.Rib;
            b.JoursTravailles = t.JoursTravailles; b.JoursAbsence = t.JoursAbsence; b.JoursConges = t.JoursConges;
            b.HeuresTravaillees = t.Heures; b.HeuresSup = t.HeuresSup; b.HeuresNuit = t.HeuresNuit;
            b.Brut = res.Brut; b.BaseCnss = res.BaseCnss; b.CnssSalarie = res.CnssSalarie; b.BrutImposable = res.BrutImposable; b.FraisProfessionnels = res.FraisProfessionnels;
            b.Deductions = res.Deductions; b.NetImposable = res.NetImposable; b.Irpp = res.Irpp; b.Css = res.Css; b.AutresRetenues = res.AutresRetenues; b.NetAPayer = res.NetAPayer;
            b.CnssPatronal = res.CnssPatronal; b.AccidentTravail = res.AccidentTravail; b.Tfp = res.Tfp; b.Foprolos = res.Foprolos; b.CoutEmployeur = res.CoutEmployeur;
            b.Utilisateur = login; b.CalculeLe = DateTime.UtcNow;
            // Contrôle du salaire minimum (SMIG mensuel selon le régime horaire)
            var smig = heuresHebdo < 48 ? p.SmigMensuel40 : p.SmigMensuel48;
            var stage = contrat?.Type is TypeContrat.Sivp or TypeContrat.Stage or TypeContrat.Apprentissage;
            b.Note = (e.TypeSalaire ?? "Mensuel") == "Mensuel" && !stage && (contrat?.SalaireBase is > 0 ? contrat.SalaireBase : e.SalaireBase) < smig
                ? $"Salaire de base inférieur au SMIG ({smig:0.000} pour {heuresHebdo:0} h / semaine)." : null;
            b.Lignes = Lignes(elements, res, p, rh.TauxAccidentTravail);
            n++;
        }
        await db.SaveChangesAsync();
        return n;
    }

    static int Age(DateOnly? naissance, DateOnly au) => naissance == null ? 0 : au.Year - naissance.Value.Year - (au < naissance.Value.AddYears(au.Year - naissance.Value.Year) ? 1 : 0);

    record Temps(decimal JoursTravailles, decimal JoursAbsence, decimal JoursConges, decimal Heures, decimal HeuresSup, decimal HeuresNuit, decimal TauxHoraire);

    /// <summary>Salaire de base selon le type de rémunération, retenues d'absence, heures supplémentaires, éléments fixes et variables.</summary>
    static Temps ConstruireElements(Employe e, ContratTravail? contrat, decimal heuresHebdo, DateOnly du, DateOnly au, List<PresenceJour> j,
        Dictionary<int, TypeAbsence> types, ParametresPaie p, ParametresRh rh, Dictionary<int, RubriquePaie> rubriques,
        List<ElementFixePaie> fixes, List<ElementVariablePaie> variables, List<ElementCalcul> el)
    {
        var salaire = contrat?.SalaireBase is > 0 ? contrat.SalaireBase : e.SalaireBase;
        var type = e.TypeSalaire ?? "Mensuel";
        var avecPresence = j.Count > 0 && !e.DispenseePointage;
        bool Paye(PresenceJour x) => x.TypeAbsenceId is int t && types.TryGetValue(t, out var ta) ? ta.Paye : true;
        var presents = j.Count(x => x.Statut is StatutPresence.Present or StatutPresence.Retard or StatutPresence.Incomplet or StatutPresence.NonPlanifie);
        var absentsInjustifies = j.Count(x => x.Statut == StatutPresence.Absent);
        var absencesNonPayees = j.Count(x => x.Statut is StatutPresence.Absence or StatutPresence.Conge && !Paye(x));
        var payesNonTravailles = j.Count(x => (x.Statut is StatutPresence.Conge or StatutPresence.Absence && Paye(x)) || x.Statut == StatutPresence.Ferie);
        var conges = j.Count(x => x.Statut == StatutPresence.Conge);
        var prevus = j.Count(x => x.MinutesPrevues > 0 || x.Statut is StatutPresence.Conge or StatutPresence.Absence or StatutPresence.Absent);
        var minSup = j.Sum(x => x.HeuresSupMin);
        var heuresNormales = j.Sum(x => Math.Max(0, x.MinutesTravaillees - x.HeuresSupMin)) / 60m;
        var heuresNuit = j.Sum(x => x.MinutesNuit) / 60m;

        // Entrée ou sortie en cours de mois : prorata calendaire
        var debut = e.DateEmbauche > du ? e.DateEmbauche : du;
        var fin = e.DateSortie != null && e.DateSortie < au ? e.DateSortie.Value : au;
        var prorata = (decimal)(fin.DayNumber - debut.DayNumber + 1) / (au.DayNumber - du.DayNumber + 1);
        decimal tauxHoraire;
        switch (type)
        {
            case "Horaire":
                tauxHoraire = e.TauxHoraire > 0 ? e.TauxHoraire : salaire;
                var h = avecPresence ? heuresNormales + payesNonTravailles * rh.HeuresJour : Montant.A3(heuresHebdo * 52m / 12m * prorata);
                el.Add(new("SB", "Salaire de base (heures)", TypeRubrique.Gain, Montant.A3(h * tauxHoraire), true, true, Base: tauxHoraire, Quantite: Math.Round(h, 2), Ordre: 10));
                break;
            case "Journalier":
                var jr = avecPresence ? presents + payesNonTravailles : Math.Round(p.JoursMois * prorata, 2);
                tauxHoraire = rh.HeuresJour > 0 ? salaire / rh.HeuresJour : 0;
                el.Add(new("SB", "Salaire de base (jours)", TypeRubrique.Gain, Montant.A3(jr * salaire), true, true, Base: salaire, Quantite: jr, Ordre: 10));
                break;
            default:
                tauxHoraire = PaieTunisie.TauxHoraireMensuel(salaire, heuresHebdo);
                el.Add(new("SB", prorata < 1 ? $"Salaire de base ({debut:dd/MM} au {fin:dd/MM})" : "Salaire de base", TypeRubrique.Gain, Montant.A3(salaire * prorata), true, true,
                    Base: salaire, Ordre: 10));
                if (p.RetenirAbsences && avecPresence)
                {
                    var abs = absentsInjustifies + absencesNonPayees;
                    if (abs > 0)
                        el.Add(new("ABSJ", $"Retenue pour absence ({abs} j{(absentsInjustifies > 0 ? $", dont {absentsInjustifies} injustifiée(s)" : "")})", TypeRubrique.Gain,
                            -Montant.A3(salaire / p.JoursMois * abs), true, true, Base: Montant.A3(salaire / p.JoursMois), Quantite: abs, Ordre: 20));
                }
                break;
        }
        if (p.PayerHeuresSup && avecPresence && minSup > 0)
        {
            var hs = Math.Round(minSup / 60m, 2);
            // Régime de 40 h : les heures entre 40 et 48 sont des heures complémentaires
            var maj = heuresHebdo < 48 ? p.MajorationHeuresComplementaires : p.MajorationHeuresSup;
            var taux = Montant.A3(tauxHoraire * (1 + maj / 100m));
            el.Add(new("HS", $"Heures supplémentaires (+{maj:0.##} %)", TypeRubrique.Gain, Montant.A3(hs * taux), true, true, Base: tauxHoraire, Taux: maj, Quantite: hs, Ordre: 30));
        }
        if (p.MajorationNuit > 0 && avecPresence && heuresNuit > 0)
            el.Add(new("NUIT", $"Majoration travail de nuit (+{p.MajorationNuit:0.##} %)", TypeRubrique.Gain, Montant.A3(heuresNuit * tauxHoraire * p.MajorationNuit / 100m), true, true,
                Base: tauxHoraire, Taux: p.MajorationNuit, Quantite: Math.Round(heuresNuit, 2), Ordre: 35));

        var ratioPresence = avecPresence && prevus > 0 ? Math.Min(1m, (decimal)(presents + payesNonTravailles) / prevus) : prorata;
        void Ajouter(RubriquePaie r, decimal montant, decimal? quantite, string? note)
        {
            if (!r.Actif) return;
            decimal valeur; decimal? @base = null, taux = null;
            switch (r.Mode)
            {
                case ModeRubrique.PourcentageBase:
                    taux = montant != 0 ? montant : r.Valeur; @base = salaire; valeur = salaire * taux.Value / 100m; break;
                case ModeRubrique.QuantiteTaux:
                    @base = montant != 0 ? montant : r.Valeur; valeur = (quantite ?? 0) * @base.Value; break;
                default:
                    valeur = montant != 0 ? montant : r.Valeur; break;
            }
            if (r.Proratisee && r.Type == TypeRubrique.Gain) valeur *= ratioPresence;
            valeur = Montant.A3(valeur);
            if (valeur == 0) return;
            el.Add(new(r.Code, string.IsNullOrWhiteSpace(note) ? r.Libelle : $"{r.Libelle} — {note}", r.Type == TypeRubrique.Retenue ? TypeRubrique.Retenue : TypeRubrique.Gain,
                valeur, r.SoumisCnss, r.SoumisIrpp, r.Exceptionnelle, @base, taux, quantite, Ordre: r.Ordre));
        }
        foreach (var f in fixes) if (rubriques.TryGetValue(f.RubriqueId, out var r)) Ajouter(r, f.Montant, f.Quantite, f.Note);
        foreach (var v in variables) if (rubriques.TryGetValue(v.RubriqueId, out var r)) Ajouter(r, v.Montant, v.Quantite, v.Note);
        return new Temps(presents, absentsInjustifies + absencesNonPayees, conges, Math.Round(heuresNormales, 2), Math.Round(minSup / 60m, 2), Math.Round(heuresNuit, 2), Montant.A3(tauxHoraire));
    }

    static List<LigneBulletin> Lignes(List<ElementCalcul> el, ResultatPaie r, ParametresPaie p, decimal tauxAt)
    {
        var l = el.OrderBy(x => x.Ordre).Select(x => new LigneBulletin
        {
            Ordre = x.Ordre, Code = x.Code, Libelle = x.Libelle, Type = x.Type, Base = x.Base, Taux = x.Taux, Quantite = x.Quantite,
            Gain = x.Type == TypeRubrique.Gain && x.Montant > 0 ? x.Montant : 0,
            Retenue = x.Type == TypeRubrique.Retenue ? x.Montant : x.Montant < 0 ? -x.Montant : 0,
            SoumisCnss = x.SoumisCnss, SoumisIrpp = x.SoumisIrpp, PretSalarieId = x.PretId,
        }).ToList();
        void C(int ordre, string code, string lib, decimal? @base, decimal? taux, decimal ret, decimal pat)
        {
            if (ret == 0 && pat == 0) return;
            l.Add(new LigneBulletin { Ordre = ordre, Code = code, Libelle = lib, Type = TypeRubrique.Cotisation, Base = @base, Taux = taux, Retenue = ret, Patronal = pat });
        }
        C(600, "CNSS", "Cotisation CNSS (y compris perte d'emploi)", r.BaseCnss, r.CnssSalarie > 0 ? p.TauxCnssSalarie + p.TauxPerteEmploiSalarie : null, r.CnssSalarie,
            r.CnssPatronal);
        C(610, "AT", "Accident du travail", r.BaseCnss, tauxAt, 0, r.AccidentTravail);
        C(650, "IRPP", "Retenue à la source IRPP", r.NetImposable, null, r.Irpp, 0);
        C(660, "CSS", "Contribution sociale de solidarité", r.NetImposable, p.TauxCss, r.Css, 0);
        C(700, "TFP", "Taxe de formation professionnelle", r.Brut, p.TauxTfp, 0, r.Tfp);
        C(710, "FOPROLOS", "FOPROLOS", r.Brut, p.TauxFoprolos, 0, r.Foprolos);
        if (r.Arrondi != 0) l.Add(new LigneBulletin { Ordre = 900, Code = "ARR", Libelle = "Arrondi du net", Type = TypeRubrique.Retenue, Retenue = -r.Arrondi });
        return l.OrderBy(x => x.Ordre).ToList();
    }

    public async Task Valider(int annee, int mois, IReadOnlyCollection<int>? ids, bool valider)
    {
        await VerifierActif();
        var periode = await Periode(annee, mois, false);
        Ouverte(periode);
        var q = db.BulletinsPaie.Where(b => b.Annee == annee && b.Mois == mois);
        if (ids is { Count: > 0 }) q = q.Where(b => ids.Contains(b.Id));
        var liste = await q.ToListAsync();
        if (valider && liste.Any(b => b.NetAPayer < 0)) throw new ErreurMetier("Un bulletin a un net négatif : réduisez les retenues avant de valider.");
        if (!valider && liste.Any(b => b.Paye)) throw new ErreurMetier("Un bulletin est déjà payé : annulez d'abord le paiement.");
        foreach (var b in liste) b.Statut = valider ? StatutBulletin.Valide : StatutBulletin.Brouillon;
        await db.SaveChangesAsync();
        await MajPrets(liste.Select(b => b.EmployeId).Distinct().ToList());
    }

    /// <summary>Prêts soldés : total des retenues sur bulletins validés.</summary>
    async Task MajPrets(List<int> employes)
    {
        var prets = await db.PretsSalaries.Where(p => employes.Contains(p.EmployeId)).ToListAsync();
        foreach (var p in prets)
        {
            p.Rembourse = await db.LignesBulletin.Where(l => l.PretSalarieId == p.Id && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide))
                .SumAsync(l => l.Retenue);
            p.Solde = p.Rembourse >= p.Montant;
        }
        await db.SaveChangesAsync();
    }

    public async Task Cloturer(int annee, int mois, string login)
    {
        var periode = await Periode(annee, mois, false);
        Ouverte(periode);
        if (!await db.BulletinsPaie.AnyAsync(b => b.Annee == annee && b.Mois == mois)) throw new ErreurMetier("Aucun bulletin dans la période.");
        if (await db.BulletinsPaie.AnyAsync(b => b.Annee == annee && b.Mois == mois && b.Statut != StatutBulletin.Valide))
            throw new ErreurMetier("Des bulletins sont encore en brouillon : validez-les ou supprimez-les.");
        periode.Statut = StatutPeriodePaie.Cloturee; periode.ClotureLe = DateTime.UtcNow; periode.CloturePar = login;
        await db.SaveChangesAsync();
    }
}
