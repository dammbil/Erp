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
public record EcartSalaire(int Annee, int Mois, decimal Paye, decimal Du, decimal Ecart);
public record ResultatChangementSalaire(int Recalcules, decimal Rappel, string? Message, List<EcartSalaire> Ecarts);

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
        var manuels = await db.RemboursementsPret.AsNoTracking().Where(r => pretIds.Contains(r.PretSalarieId))
            .GroupBy(r => r.PretSalarieId).Select(g => new { Id = g.Key, Total = g.Sum(x => x.Montant) }).ToDictionaryAsync(x => x.Id, x => x.Total);
        var cessions = await db.CessionsSalaire.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && x.Statut == StatutCession.Active && x.DebutRetenue <= cle
            && (x.FinRetenue == null || x.FinRetenue >= cle)).ToListAsync();
        var cessionIds = cessions.Select(x => x.Id).ToList();
        var dejaRetenu = await db.LignesBulletin.AsNoTracking()
            .Where(l => l.CessionSalaireId != null && cessionIds.Contains(l.CessionSalaireId.Value)
                && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide && (b.Annee * 100 + b.Mois) != cle))
            .GroupBy(l => l.CessionSalaireId!.Value).Select(g => new { Id = g.Key, Total = g.Sum(x => x.Retenue) }).ToDictionaryAsync(x => x.Id, x => x.Total);
        var misesAPied = await db.SanctionsDisciplinaires.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && x.Statut == StatutSanction.Notifiee && x.SansSalaire
            && (x.Type == TypeSanction.MiseAPiedConservatoire || x.Type == TypeSanction.MiseAPiedDisciplinaire) && x.Du != null && x.Du <= au && (x.Au ?? x.Du) >= du).ToListAsync();
        var heuresSup = await db.HeuresSupSaisies.AsNoTracking().Where(x => ids.Contains(x.EmployeId) && x.Statut == StatutHeuresSup.Approuvee && x.Date >= du && x.Date <= au).ToListAsync();
        var feries = (await db.JoursFeries.AsNoTracking().Where(f => f.Date >= du && f.Date <= au && f.Chome).Select(f => f.Date).ToListAsync()).ToHashSet();
        var contrats = await db.ContratsTravail.AsNoTracking().Where(c => ids.Contains(c.EmployeId) && c.Statut != StatutContrat.Brouillon && c.DateDebut <= au
                && (c.DateFin == null || c.DateFin >= du)).ToListAsync();
        var ayants = await db.AyantsDroit.AsNoTracking().Where(a => ids.Contains(a.EmployeId) && a.ACharge).ToListAsync();
        var historiques = (await db.HistoriquesSalaire.AsNoTracking().Where(h => ids.Contains(h.EmployeId)).ToListAsync())
            .GroupBy(h => h.EmployeId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.DateEffet).ToList());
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
            var hist = historiques.GetValueOrDefault(e.Id) ?? [];
            // Jours de mise à pied sans salaire du mois (bornés à la présence de l'employé dans l'entreprise)
            var debutE = e.DateEmbauche > du ? e.DateEmbauche : du;
            var finE = e.DateSortie != null && e.DateSortie < au ? e.DateSortie.Value : au;
            var mesMap = misesAPied.Where(x => x.EmployeId == e.Id).Select(x => (S: x, De: x.Du!.Value < debutE ? debutE : x.Du.Value, A: (x.Au ?? x.Du!.Value) > finE ? finE : (x.Au ?? x.Du!.Value)))
                .Where(x => x.De <= x.A).ToList();
            var joursMap = new HashSet<DateOnly>();
            foreach (var x in mesMap) for (var d = x.De; d <= x.A; d = d.AddDays(1)) joursMap.Add(d);
            var t = ConstruireElements(e, contrat, hist, heuresHebdo, du, au, mesJours, types, p, rh, rubriques,
                fixes.Where(x => x.EmployeId == e.Id).ToList(), variables.Where(x => x.EmployeId == e.Id).ToList(), elements, joursMap);
            var vigueur = SalaireAu(e, contrat, hist, au);
            foreach (var x in mesMap)
            {
                // Jours ouvrables : ceux du planning si la présence est suivie, sinon du lundi au samedi hors fériés
                var parPlanning = mesJours.Where(j => j.Date >= x.De && j.Date <= x.A).ToList();
                var nbJours = parPlanning.Count > 0 && !e.DispenseePointage
                    ? parPlanning.Count(j => j.MinutesPrevues > 0 || j.Statut is StatutPresence.Absent or StatutPresence.Absence or StatutPresence.Conge)
                    : RetenuesSalaire.JoursOuvrables(x.De, x.A, feries);
                if (nbJours <= 0) continue;
                decimal parJour; decimal? bJour;
                switch (vigueur.Type)
                {
                    // Horaire ou journalier avec présence : les jours non travaillés ne sont déjà pas payés
                    case "Horaire" when parPlanning.Count > 0 && !e.DispenseePointage: continue;
                    case "Journalier" when parPlanning.Count > 0 && !e.DispenseePointage: continue;
                    case "Horaire": parJour = (vigueur.TauxHoraire > 0 ? vigueur.TauxHoraire : vigueur.Salaire) * rh.HeuresJour; break;
                    case "Journalier": parJour = vigueur.Salaire; break;
                    default: parJour = vigueur.Salaire / p.JoursMois; break;
                }
                bJour = Montant.A3(parJour);
                elements.Add(new("MAP", $"{RetenuesSalaire.Libelle(x.S.Type)} {x.S.Numero} ({x.De:dd/MM} au {x.A:dd/MM}, {nbJours} j)", TypeRubrique.Gain,
                    -Montant.A3(parJour * nbJours), true, true, Base: bJour, Quantite: nbJours, Ordre: 22, SanctionId: x.S.Id));
            }
            // Heures sup. saisies et approuvées, par catégorie et majoration
            foreach (var g in heuresSup.Where(x => x.EmployeId == e.Id).GroupBy(x => (x.Categorie, Maj: RetenuesSalaire.Majoration(p, x.Categorie, heuresHebdo, x.Majoration))))
            {
                var h = Math.Round(g.Sum(x => x.Heures), 2);
                var taux = Montant.A3(t.TauxHoraire * (1 + g.Key.Maj / 100m));
                elements.Add(new("HS", $"{RetenuesSalaire.Libelle(g.Key.Categorie)} (+{g.Key.Maj:0.##} %)", TypeRubrique.Gain, Montant.A3(h * taux), true, true,
                    Base: t.TauxHoraire, Taux: g.Key.Maj, Quantite: h, Ordre: 31));
            }
            var hsSaisies = heuresSup.Where(x => x.EmployeId == e.Id).Sum(x => x.Heures);
            foreach (var pr in prets.Where(x => x.EmployeId == e.Id))
            {
                if (pr.EstReporte(cle)) continue;
                var reste = pr.Montant - remboursements.GetValueOrDefault(pr.Id) - manuels.GetValueOrDefault(pr.Id);
                var r = Montant.A3(Math.Min(pr.Mensualite, reste));
                if (r > 0)
                    elements.Add(new(pr.Type == TypePret.Avance ? "AVANCE" : "PRET", $"{(pr.Type == TypePret.Avance ? "Avance sur salaire" : "Remboursement de prêt")} du {pr.Date:dd/MM/yyyy} (reste {reste - r:0.000})",
                        TypeRubrique.Retenue, r, false, false, PretId: pr.Id, Ordre: 850));
            }
            var situation = Situation(p, e, contrat, ayants.Where(a => a.EmployeId == e.Id).ToList(), rh.TauxAccidentTravail, au);
            var res = MoteurPaie.Calculer(p, situation, elements);
            // Cessions, saisies et pensions : dans la quotité du net restant après les autres retenues
            var mesCessions = cessions.Where(x => x.EmployeId == e.Id).ToList();
            string? noteCessions = null;
            if (mesCessions.Count > 0)
            {
                var dues = mesCessions.Select(c => new CessionDue(c.Id, c.Type, c.DateActe,
                    c.Pourcentage > 0 ? Montant.A3(Math.Max(0, res.NetAPayer) * c.Pourcentage / 100m) : c.Mensualite,
                    c.MontantTotal is decimal tot ? Math.Max(0, tot - dejaRetenu.GetValueOrDefault(c.Id)) : null)).ToList();
                var parts = RetenuesSalaire.Repartir(res.NetAPayer, p.QuotiteCessible, p.NetMinimumProtege, dues);
                foreach (var part in parts.Where(x => x.Montant > 0))
                {
                    var c = mesCessions.First(x => x.Id == part.Id);
                    var reste = c.MontantTotal is decimal tot ? $", reste {tot - dejaRetenu.GetValueOrDefault(c.Id) - part.Montant:0.000}" : "";
                    elements.Add(new(c.Type == TypeCession.PensionAlimentaire ? "PENSION" : c.Type == TypeCession.CessionVolontaire ? "CESSION" : "SAISIE",
                        $"{RetenuesSalaire.Libelle(c.Type)} — {c.Beneficiaire}{(string.IsNullOrWhiteSpace(c.Reference) ? "" : $" ({c.Reference})")}{reste}",
                        TypeRubrique.Retenue, part.Montant, false, false, Ordre: 860, CessionId: c.Id));
                }
                var manque = parts.Sum(x => x.NonRetenu);
                if (manque > 0) noteCessions = $"Cessions / saisies : {manque:0.000} non retenus faute de quotité disponible.";
                if (parts.Any(x => x.Montant > 0)) res = MoteurPaie.Calculer(p, situation, elements);
            }

            if (b == null)
            {
                b = new BulletinPaie { PeriodePaieId = periode.Id, Annee = annee, Mois = mois, EmployeId = e.Id, Numero = $"BP{annee}{mois:00}-{e.Matricule}" };
                db.BulletinsPaie.Add(b);
            }
            else db.LignesBulletin.RemoveRange(b.Lignes);
            b.Matricule = e.Matricule; b.NomComplet = e.NomComplet; b.Cin = e.Cin; b.NumeroCnss = e.NumeroCnss; b.Service = e.Service?.Libelle; b.Fonction = e.Fonction?.Libelle;
            b.Categorie = contrat?.Categorie ?? e.Categorie; b.Echelon = contrat?.Echelon ?? e.Echelon; b.TypeContrat = contrat?.Type.ToString();
            b.SituationFamiliale = e.SituationFamiliale.ToString(); b.EnfantsACharge = situation.Enfants.Count; b.ChefDeFamille = situation.ChefDeFamille; b.DateEmbauche = e.DateAnciennete ?? e.DateEmbauche;
            var enVigueur = SalaireAu(e, contrat, hist, au);
            b.TypeSalaire = enVigueur.Type; b.SalaireBase = enVigueur.Salaire; b.TauxHoraire = t.TauxHoraire; b.HeuresHebdomadaires = heuresHebdo;
            b.ModePaiement = e.ModePaiementSalaire; b.Rib = e.Rib;
            b.JoursTravailles = t.JoursTravailles; b.JoursAbsence = t.JoursAbsence; b.JoursConges = t.JoursConges;
            b.HeuresTravaillees = t.Heures; b.HeuresSup = t.HeuresSup + Math.Round(hsSaisies, 2); b.HeuresNuit = t.HeuresNuit;
            b.Brut = res.Brut; b.BaseCnss = res.BaseCnss; b.CnssSalarie = res.CnssSalarie; b.BrutImposable = res.BrutImposable; b.FraisProfessionnels = res.FraisProfessionnels;
            b.Deductions = res.Deductions; b.NetImposable = res.NetImposable; b.Irpp = res.Irpp; b.Css = res.Css; b.AutresRetenues = res.AutresRetenues; b.NetAPayer = res.NetAPayer;
            b.CnssPatronal = res.CnssPatronal; b.AccidentTravail = res.AccidentTravail; b.Tfp = res.Tfp; b.Foprolos = res.Foprolos; b.CoutEmployeur = res.CoutEmployeur;
            b.Utilisateur = login; b.CalculeLe = DateTime.UtcNow;
            // Contrôle du salaire minimum (SMIG mensuel selon le régime horaire)
            var smig = heuresHebdo < 48 ? p.SmigMensuel40 : p.SmigMensuel48;
            var stage = contrat?.Type is TypeContrat.Sivp or TypeContrat.Stage or TypeContrat.Apprentissage;
            var notes = new List<string>();
            if (enVigueur.Type == "Mensuel" && !stage && enVigueur.Salaire < smig)
                notes.Add(MoteurPaie.Jordanie(p) ? $"Salaire de base inférieur au salaire minimum ({smig:0.000} JOD)." : $"Salaire de base inférieur au SMIG ({smig:0.000} pour {heuresHebdo:0} h / semaine).");
            if (noteCessions != null) notes.Add(noteCessions);
            if (p.PlafondHeuresSupAnnuel > 0)
            {
                var hsAnnee = await db.BulletinsPaie.AsNoTracking().Where(x => x.EmployeId == e.Id && x.Annee == annee && x.Mois < mois).SumAsync(x => (decimal?)x.HeuresSup) ?? 0;
                var total = hsAnnee + t.HeuresSup + hsSaisies;
                if (total > p.PlafondHeuresSupAnnuel) notes.Add($"Heures sup. de l'année : {total:0.##} h, au-delà du plafond de {p.PlafondHeuresSupAnnuel:0.##} h.");
            }
            b.Note = notes.Count > 0 ? string.Join(" ", notes) : null;
            b.Lignes = Lignes(elements, res, p, rh.TauxAccidentTravail);
            n++;
        }
        await db.SaveChangesAsync();
        return n;
    }

    static int Age(DateOnly? naissance, DateOnly au) => naissance == null ? 0 : au.Year - naissance.Value.Year - (au < naissance.Value.AddYears(au.Year - naissance.Value.Year) ? 1 : 0);

    /// <summary>Situation familiale et fiscale de l'employé à une date : chef de famille, enfants et parents à charge, contrat.</summary>
    public static SituationPaie Situation(ParametresPaie p, Employe e, ContratTravail? contrat, List<AyantDroit> mesAyants, decimal tauxAt, DateOnly au)
    {
        var enfants = mesAyants.Any(a => a.Lien == "Enfant")
            // Enfant de moins de 20 ans, étudiant de moins de 25 ans (non boursier : déduction majorée), handicapé quel que soit l'âge
            ? mesAyants.Where(a => a.Lien == "Enfant" && (a.Handicape || a.DateNaissance == null || Age(a.DateNaissance, au) < 20 || (a.Scolarise && Age(a.DateNaissance, au) < 25)))
                .Select(a => new EnfantCalcul(a.Scolarise && Age(a.DateNaissance, au) >= 20, a.Handicape)).ToList()
            : Enumerable.Range(0, Math.Max(0, e.EnfantsACharge)).Select(_ => new EnfantCalcul()).ToList();
        var parents = mesAyants.Count(a => a.Lien == "Parent");
        // Jordanie : le conjoint est une personne à charge quel que soit le sexe du salarié (exonération « personnes à charge » unique)
        var chef = e.ChefDeFamille || (e.SituationFamiliale == SituationFamiliale.Marie && (MoteurPaie.Jordanie(p) ? !e.ConjointSalarie : e.Sexe == Sexe.Homme));
        return new SituationPaie(chef, enfants, parents, contrat?.Type.ToString(), tauxAt, ExonerationsSupplementaires: e.ExonerationsSupplementaires);
    }

    /// <summary>Calcul du bulletin selon le pays (moteur de paie).</summary>
    public static ResultatPaie CalculerPaie(ParametresPaie p, SituationPaie s, IReadOnlyList<ElementCalcul> elements) => MoteurPaie.Calculer(p, s, elements);

    record Temps(decimal JoursTravailles, decimal JoursAbsence, decimal JoursConges, decimal Heures, decimal HeuresSup, decimal HeuresNuit, decimal TauxHoraire);

    public record SalaireVigueur(DateOnly De, DateOnly A, decimal Salaire, string Type, decimal TauxHoraire);

    /// <summary>Salaire en vigueur à une date : historique daté, sinon contrat, sinon fiche employé.</summary>
    public static SalaireVigueur SalaireAu(Employe e, ContratTravail? contrat, List<HistoriqueSalaire> hist, DateOnly d)
    {
        var h = hist.Where(x => x.DateEffet <= d).OrderBy(x => x.DateEffet).LastOrDefault() ?? (hist.Count > 0 && hist[0].DateEffet > d ? hist[0] : null);
        if (h != null) return new(d, d, h.SalaireBase, h.TypeSalaire ?? e.TypeSalaire ?? "Mensuel", h.TauxHoraire);
        return new(d, d, contrat?.SalaireBase is > 0 ? contrat.SalaireBase : e.SalaireBase, e.TypeSalaire ?? "Mensuel", e.TauxHoraire);
    }

    /// <summary>Périodes de salaire homogène entre deux dates (un changement en cours de mois donne deux périodes).</summary>
    public static List<SalaireVigueur> Segments(Employe e, ContratTravail? contrat, List<HistoriqueSalaire> hist, DateOnly de, DateOnly a)
    {
        var bornes = new List<DateOnly> { de };
        bornes.AddRange(hist.Select(h => h.DateEffet).Where(x => x > de && x <= a).Distinct().OrderBy(x => x));
        var res = new List<SalaireVigueur>();
        for (var i = 0; i < bornes.Count; i++)
        {
            var fin = i + 1 < bornes.Count ? bornes[i + 1].AddDays(-1) : a;
            var s = SalaireAu(e, contrat, hist, bornes[i]);
            if (res.Count > 0 && res[^1].Salaire == s.Salaire && res[^1].Type == s.Type && res[^1].TauxHoraire == s.TauxHoraire) res[^1] = res[^1] with { A = fin };
            else res.Add(s with { De = bornes[i], A = fin });
        }
        return res;
    }

    /// <summary>
    /// Salaire de base selon le type de rémunération et le salaire en vigueur jour par jour (historique),
    /// retenues d'absence, heures supplémentaires, éléments fixes et variables.
    /// </summary>
    static Temps ConstruireElements(Employe e, ContratTravail? contrat, List<HistoriqueSalaire> hist, decimal heuresHebdo, DateOnly du, DateOnly au, List<PresenceJour> j,
        Dictionary<int, TypeAbsence> types, ParametresPaie p, ParametresRh rh, Dictionary<int, RubriquePaie> rubriques,
        List<ElementFixePaie> fixes, List<ElementVariablePaie> variables, List<ElementCalcul> el, ISet<DateOnly>? joursMap = null)
    {
        joursMap ??= new HashSet<DateOnly>();
        // Les jours de mise à pied sont retenus à part (ligne MAP) : pas en absence
        j = j.Where(x => !joursMap.Contains(x.Date)).ToList();
        var avecPresence = j.Count > 0 && !e.DispenseePointage;
        bool Paye(PresenceJour x) => x.TypeAbsenceId is int t && types.TryGetValue(t, out var ta) ? ta.Paye : true;
        bool Present(PresenceJour x) => x.Statut is StatutPresence.Present or StatutPresence.Retard or StatutPresence.Incomplet or StatutPresence.NonPlanifie;
        bool AbsentRetenu(PresenceJour x) => x.Statut == StatutPresence.Absent || (x.Statut is StatutPresence.Absence or StatutPresence.Conge && !Paye(x));
        bool PayeNonTravaille(PresenceJour x) => (x.Statut is StatutPresence.Conge or StatutPresence.Absence && Paye(x)) || x.Statut == StatutPresence.Ferie;
        var presents = j.Count(Present);
        var absentsInjustifies = j.Count(x => x.Statut == StatutPresence.Absent);
        var absencesNonPayees = j.Count(x => x.Statut is StatutPresence.Absence or StatutPresence.Conge && !Paye(x));
        var payesNonTravailles = j.Count(PayeNonTravaille);
        var conges = j.Count(x => x.Statut == StatutPresence.Conge);
        var prevus = j.Count(x => x.MinutesPrevues > 0 || x.Statut is StatutPresence.Conge or StatutPresence.Absence or StatutPresence.Absent);
        var minSup = j.Sum(x => x.HeuresSupMin);
        var heuresNormales = j.Sum(x => Math.Max(0, x.MinutesTravaillees - x.HeuresSupMin)) / 60m;
        var heuresNuit = j.Sum(x => x.MinutesNuit) / 60m;

        // Entrée ou sortie en cours de mois, changement de salaire : une ligne par période, au prorata calendaire
        var debut = e.DateEmbauche > du ? e.DateEmbauche : du;
        var fin = e.DateSortie != null && e.DateSortie < au ? e.DateSortie.Value : au;
        var joursMois = (decimal)(au.DayNumber - du.DayNumber + 1);
        var prorata = (fin.DayNumber - debut.DayNumber + 1) / joursMois;
        var segments = Segments(e, contrat, hist, debut, fin);
        var plusieurs = segments.Count > 1;
        var dernier = segments[^1];
        var salaire = dernier.Salaire;   // en vigueur en fin de mois : taux horaire, primes en %, retenues
        decimal tauxHoraire = 0;
        foreach (var sg in segments)
        {
            var js = j.Where(x => x.Date >= sg.De && x.Date <= sg.A).ToList();
            var part = (sg.A.DayNumber - sg.De.DayNumber + 1) / joursMois;
            var periode = plusieurs || prorata < 1 ? $" ({sg.De:dd/MM} au {sg.A:dd/MM})" : "";
            switch (sg.Type)
            {
                case "Horaire":
                    var taux = sg.TauxHoraire > 0 ? sg.TauxHoraire : sg.Salaire;
                    tauxHoraire = taux;
                    var h = avecPresence ? js.Sum(x => Math.Max(0, x.MinutesTravaillees - x.HeuresSupMin)) / 60m + js.Count(PayeNonTravaille) * rh.HeuresJour
                        : Montant.A3(heuresHebdo * 52m / 12m * part);
                    el.Add(new("SB", "Salaire de base (heures)" + periode, TypeRubrique.Gain, Montant.A3(h * taux), true, true, Base: taux, Quantite: Math.Round(h, 2), Ordre: 10));
                    break;
                case "Journalier":
                    var jr = avecPresence ? js.Count(Present) + js.Count(PayeNonTravaille) : Math.Round(p.JoursMois * part, 2);
                    tauxHoraire = rh.HeuresJour > 0 ? sg.Salaire / rh.HeuresJour : 0;
                    el.Add(new("SB", "Salaire de base (jours)" + periode, TypeRubrique.Gain, Montant.A3(jr * sg.Salaire), true, true, Base: sg.Salaire, Quantite: jr, Ordre: 10));
                    break;
                default:
                    tauxHoraire = PaieTunisie.TauxHoraireMensuel(sg.Salaire, heuresHebdo);
                    el.Add(new("SB", "Salaire de base" + periode, TypeRubrique.Gain, Montant.A3(sg.Salaire * part), true, true, Base: sg.Salaire, Ordre: 10));
                    if (p.RetenirAbsences && avecPresence)
                    {
                        var abs = js.Count(AbsentRetenu);
                        var inj = js.Count(x => x.Statut == StatutPresence.Absent);
                        if (abs > 0)
                            el.Add(new("ABSJ", $"Retenue pour absence ({abs} j{(inj > 0 ? $", dont {inj} injustifiée(s)" : "")}){(plusieurs ? periode : "")}", TypeRubrique.Gain,
                                -Montant.A3(sg.Salaire / p.JoursMois * abs), true, true, Base: Montant.A3(sg.Salaire / p.JoursMois), Quantite: abs, Ordre: 20));
                    }
                    break;
            }
        }
        if (p.PayerHeuresSup && !p.ValiderHeuresSup && avecPresence && minSup > 0)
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
        return new Temps(presents, absentsInjustifies + absencesNonPayees, conges, Math.Round(heuresNormales, 2), p.ValiderHeuresSup ? 0 : Math.Round(minSup / 60m, 2), Math.Round(heuresNuit, 2), Montant.A3(tauxHoraire));
    }

    static List<LigneBulletin> Lignes(List<ElementCalcul> el, ResultatPaie r, ParametresPaie p, decimal tauxAt)
    {
        var l = el.OrderBy(x => x.Ordre).Select(x => new LigneBulletin
        {
            Ordre = x.Ordre, Code = x.Code, Libelle = x.Libelle, Type = x.Type, Base = x.Base, Taux = x.Taux, Quantite = x.Quantite,
            Gain = x.Type == TypeRubrique.Gain && x.Montant > 0 ? x.Montant : 0,
            Retenue = x.Type == TypeRubrique.Retenue ? x.Montant : x.Montant < 0 ? -x.Montant : 0,
            SoumisCnss = x.SoumisCnss, SoumisIrpp = x.SoumisIrpp, PretSalarieId = x.PretId, CessionSalaireId = x.CessionId, SanctionDisciplinaireId = x.SanctionId,
        }).ToList();
        void C(int ordre, string code, string lib, decimal? @base, decimal? taux, decimal ret, decimal pat)
        {
            if (ret == 0 && pat == 0) return;
            l.Add(new LigneBulletin { Ordre = ordre, Code = code, Libelle = lib, Type = TypeRubrique.Cotisation, Base = @base, Taux = taux, Retenue = ret, Patronal = pat });
        }
        if (MoteurPaie.Jordanie(p))
        {
            C(600, "SSC", "Sécurité sociale (SSC) — vieillesse, chômage / employeur : + accident du travail, maternité", r.BaseCnss,
                r.CnssSalarie > 0 ? p.TauxCnssSalarie + p.TauxPerteEmploiSalarie : null, r.CnssSalarie, r.CnssPatronal);
            C(610, "AT", "Accident du travail (taux complémentaire)", r.BaseCnss, tauxAt, 0, r.AccidentTravail);
            C(650, "IR", "Impôt sur le revenu (retenue mensuelle ISTD)", r.NetImposable, null, r.Irpp, 0);
            C(660, "CN", "Contribution nationale (1 % au-delà de 200 000 JOD / an)", r.NetImposable, p.TauxCss, r.Css, 0);
        }
        else
        {
            C(600, "CNSS", "Cotisation CNSS (y compris perte d'emploi)", r.BaseCnss, r.CnssSalarie > 0 ? p.TauxCnssSalarie + p.TauxPerteEmploiSalarie : null, r.CnssSalarie,
                r.CnssPatronal);
            C(610, "AT", "Accident du travail", r.BaseCnss, tauxAt, 0, r.AccidentTravail);
            C(650, "IRPP", "Retenue à la source IRPP", r.NetImposable, null, r.Irpp, 0);
            C(660, "CSS", "Contribution sociale de solidarité", r.NetImposable, p.TauxCss, r.Css, 0);
        }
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
    public async Task MajPrets(List<int> employes)
    {
        var prets = await db.PretsSalaries.Where(p => employes.Contains(p.EmployeId)).ToListAsync();
        foreach (var p in prets)
        {
            p.Rembourse = await db.LignesBulletin.Where(l => l.PretSalarieId == p.Id && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide))
                .SumAsync(l => l.Retenue) + await db.RemboursementsPret.Where(r => r.PretSalarieId == p.Id).SumAsync(r => r.Montant);
            p.Solde = p.Rembourse >= p.Montant;
        }
        var cessions = await db.CessionsSalaire.Where(c => employes.Contains(c.EmployeId)).ToListAsync();
        foreach (var c in cessions)
        {
            c.Retenu = await db.LignesBulletin.Where(l => l.CessionSalaireId == c.Id && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide))
                .SumAsync(l => l.Retenue);
            if (c.MontantTotal is decimal tot && c.Retenu >= tot && c.Statut == StatutCession.Active) c.Statut = StatutCession.Soldee;
            else if (c.Statut == StatutCession.Soldee && (c.MontantTotal == null || c.Retenu < c.MontantTotal)) c.Statut = StatutCession.Active;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Après un changement de salaire daté : les bulletins en brouillon concernés sont recalculés ; pour les mois déjà validés
    /// ou clôturés, la différence de salaire de base est versée (ou reprise) en rappel sur le prochain mois ouvert.
    /// Les bulletins validés ne sont jamais modifiés : ils gardent le salaire de leur calcul.
    /// </summary>
    public async Task<ResultatChangementSalaire> AppliquerChangementSalaire(int employeId, DateOnly dateEffet, bool rappel, string login)
    {
        var prm = await db.Parametres.AsNoTracking().FirstAsync();
        if (!prm.PaieActive || !prm.RhActive) return new(0, 0, null, []);
        var e = await db.Employes.AsNoTracking().FirstAsync(x => x.Id == employeId);
        var hist = await db.HistoriquesSalaire.AsNoTracking().Where(h => h.EmployeId == employeId).OrderBy(h => h.DateEffet).ToListAsync();
        var contrat = await db.ContratsTravail.AsNoTracking().Where(c => c.EmployeId == employeId && c.Statut != StatutContrat.Brouillon).OrderByDescending(c => c.DateDebut).FirstOrDefaultAsync();
        var p = await Parametres();
        var cle = dateEffet.Year * 100 + dateEffet.Month;
        var bulletins = await db.BulletinsPaie.AsNoTracking().Include(b => b.Lignes).Where(b => b.EmployeId == employeId && b.Annee * 100 + b.Mois >= cle)
            .OrderBy(b => b.Annee).ThenBy(b => b.Mois).ToListAsync();
        var periodes = await db.PeriodesPaie.AsNoTracking().Where(x => x.Annee * 100 + x.Mois >= cle).ToDictionaryAsync(x => x.Annee * 100 + x.Mois);
        bool Close(int a, int m) => periodes.TryGetValue(a * 100 + m, out var pp) && pp.Statut == StatutPeriodePaie.Cloturee;
        var recalcules = 0;
        var ecarts = new List<EcartSalaire>();
        foreach (var b in bulletins)
        {
            if (b.Statut == StatutBulletin.Brouillon && !Close(b.Annee, b.Mois))
            {
                await Calculer(b.Annee, b.Mois, [employeId], login);
                recalcules++;
                continue;
            }
            // Mois validé ou clôturé : salaire de base dû avec le nouvel historique − salaire de base payé
            var du = new DateOnly(b.Annee, b.Mois, 1); var au = du.AddMonths(1).AddDays(-1);
            var deb = e.DateEmbauche > du ? e.DateEmbauche : du;
            var fin = e.DateSortie != null && e.DateSortie < au ? e.DateSortie.Value : au;
            if (fin < deb) continue;
            var sb = b.Lignes.Where(l => l.Code == "SB").ToList();
            var abs = b.Lignes.Where(l => l.Code == "ABSJ").ToList();
            var paye = sb.Sum(l => l.Gain) - abs.Sum(l => l.Retenue);
            var segs = Segments(e, contrat, hist, deb, fin);
            var joursMois = (decimal)(au.DayNumber - du.DayNumber + 1);
            var finVig = segs[^1];
            decimal du_;
            if (finVig.Type == "Mensuel" || (finVig.Type != "Horaire" && finVig.Type != "Journalier"))
                du_ = segs.Sum(sg => Montant.A3(sg.Salaire * (sg.A.DayNumber - sg.De.DayNumber + 1) / joursMois))
                      - Montant.A3(finVig.Salaire / p.JoursMois * abs.Sum(l => l.Quantite ?? 0));
            else
            {
                var taux = finVig.Type == "Horaire" ? (finVig.TauxHoraire > 0 ? finVig.TauxHoraire : finVig.Salaire) : finVig.Salaire;
                du_ = Montant.A3(sb.Sum(l => l.Quantite ?? 0) * taux);
            }
            var ecart = Montant.A3(du_ - paye);
            if (ecart != 0) ecarts.Add(new EcartSalaire(b.Annee, b.Mois, paye, du_, ecart));
        }
        string? message = null;
        var total = ecarts.Sum(x => x.Ecart);
        if (rappel && total != 0)
        {
            // Prochain mois ouvert dont le bulletin n'est pas validé, à partir du mois courant
            var auj = DateOnly.FromDateTime(DateTime.Today);
            var cible = new DateOnly(auj.Year, auj.Month, 1);
            for (var i = 0; i < 24; i++)
            {
                var c = cible;
                var bc = await db.BulletinsPaie.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeId == employeId && x.Annee == c.Year && x.Mois == c.Month);
                if (!Close(c.Year, c.Month) && !await db.PeriodesPaie.AnyAsync(x => x.Annee == c.Year && x.Mois == c.Month && x.Statut == StatutPeriodePaie.Cloturee)
                    && bc?.Statut != StatutBulletin.Valide) break;
                cible = cible.AddMonths(1);
            }
            var rub = await db.RubriquesPaie.FirstOrDefaultAsync(r => r.Code == "RAPPEL");
            if (rub == null)
            {
                rub = new RubriquePaie { Code = "RAPPEL", Libelle = "Rappel de salaire", Type = TypeRubrique.Gain, Ordre = 420, Exceptionnelle = true };
                db.RubriquesPaie.Add(rub);
                await db.SaveChangesAsync();
            }
            const string prefixe = "Rappel automatique";
            var anciens = await db.ElementsVariablesPaie.Where(v => v.EmployeId == employeId && v.Annee == cible.Year && v.Mois == cible.Month && v.RubriqueId == rub.Id
                && v.Note != null && v.Note.StartsWith(prefixe)).ToListAsync();
            db.ElementsVariablesPaie.RemoveRange(anciens);
            var periodeTxt = ecarts.Count == 1 ? $"{ecarts[0].Mois:00}/{ecarts[0].Annee}" : $"{ecarts[0].Mois:00}/{ecarts[0].Annee} à {ecarts[^1].Mois:00}/{ecarts[^1].Annee}";
            db.ElementsVariablesPaie.Add(new ElementVariablePaie
            {
                EmployeId = employeId, Annee = cible.Year, Mois = cible.Month, RubriqueId = rub.Id, Montant = total, Utilisateur = login,
                Note = $"{prefixe} : salaire du {dateEffet:dd/MM/yyyy}, mois {periodeTxt}",
            });
            await db.SaveChangesAsync();
            message = $"Rappel de {total:0.000} sur la paie de {cible.Month:00}/{cible.Year} ({ecarts.Count} mois déjà validé(s)).";
            if (await db.BulletinsPaie.AnyAsync(x => x.EmployeId == employeId && x.Annee == cible.Year && x.Mois == cible.Month && x.Statut == StatutBulletin.Brouillon))
                await Calculer(cible.Year, cible.Month, [employeId], login);
        }
        else if (total != 0) message = $"Écart de {total:0.000} sur {ecarts.Count} mois validé(s), sans rappel généré.";
        return new(recalcules, total, message, ecarts);
    }

    /// <summary>Premier mois (à partir du mois courant) ouvert et dont le bulletin de l'employé n'est pas validé.</summary>
    public async Task<DateOnly> ProchainMoisOuvert(int employeId)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var c = new DateOnly(auj.Year, auj.Month, 1);
        for (var i = 0; i < 24; i++, c = c.AddMonths(1))
        {
            var cc = c;
            if (await db.PeriodesPaie.AnyAsync(x => x.Annee == cc.Year && x.Mois == cc.Month && x.Statut == StatutPeriodePaie.Cloturee)) continue;
            if (await db.BulletinsPaie.AnyAsync(x => x.EmployeId == employeId && x.Annee == cc.Year && x.Mois == cc.Month && x.Statut == StatutBulletin.Valide)) continue;
            break;
        }
        return c;
    }

    /// <summary>
    /// Ajoute un élément variable de régularisation (rappel positif ou reprise négative) sur le prochain mois ouvert
    /// et recalcule le bulletin s'il est en brouillon. Renvoie le mois choisi.
    /// </summary>
    public async Task<DateOnly> AjouterRegularisation(int employeId, decimal montant, string note, string login, bool imposable = true)
    {
        var cible = await ProchainMoisOuvert(employeId);
        var code = imposable ? "RAPPEL" : "REGUL";
        var rub = await db.RubriquesPaie.FirstOrDefaultAsync(r => r.Code == code);
        if (rub == null)
        {
            rub = imposable
                ? new RubriquePaie { Code = "RAPPEL", Libelle = "Rappel de salaire", Type = TypeRubrique.Gain, Ordre = 420, Exceptionnelle = true }
                : new RubriquePaie { Code = "REGUL", Libelle = "Régularisation non soumise", Type = TypeRubrique.Gain, Ordre = 430, SoumisCnss = false, SoumisIrpp = false };
            db.RubriquesPaie.Add(rub);
            await db.SaveChangesAsync();
        }
        db.ElementsVariablesPaie.Add(new ElementVariablePaie { EmployeId = employeId, Annee = cible.Year, Mois = cible.Month, RubriqueId = rub.Id, Montant = Montant.A3(montant), Note = note, Utilisateur = login });
        await db.SaveChangesAsync();
        if (await db.BulletinsPaie.AnyAsync(x => x.EmployeId == employeId && x.Annee == cible.Year && x.Mois == cible.Month && x.Statut == StatutBulletin.Brouillon))
            await Calculer(cible.Year, cible.Month, [employeId], login);
        return cible;
    }

    /// <summary>Recalcule les bulletins en brouillon (période ouverte) d'un employé entre deux dates, après un changement qui les concerne.</summary>
    public async Task RecalculerBrouillons(int employeId, DateOnly du, DateOnly au, string login)
    {
        var prm = await db.Parametres.AsNoTracking().FirstAsync();
        if (!prm.PaieActive || !prm.RhActive) return;
        var de = du.Year * 100 + du.Month; var a = au.Year * 100 + au.Month;
        var mois = await db.BulletinsPaie.AsNoTracking().Where(b => b.EmployeId == employeId && b.Statut == StatutBulletin.Brouillon && b.Annee * 100 + b.Mois >= de && b.Annee * 100 + b.Mois <= a)
            .Select(b => new { b.Annee, b.Mois }).ToListAsync();
        foreach (var m in mois)
            if (!await db.PeriodesPaie.AnyAsync(x => x.Annee == m.Annee && x.Mois == m.Mois && x.Statut == StatutPeriodePaie.Cloturee))
                await Calculer(m.Annee, m.Mois, [employeId], login);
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
