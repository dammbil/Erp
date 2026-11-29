using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record CorrectionPresence(DateTime? Entree, DateTime? Sortie, StatutPresence? Statut, int? TypeAbsenceId, int? MinutesTravaillees, string? Commentaire);

/// <summary>Horaire prévu d'un employé pour un jour, et d'où il vient.</summary>
public record JourPlanifie(int? HoraireId, string Source);

/// <summary>
/// Présence : planning prévu (fixe par planning type, ou dynamique par affectations datées), calcul journalier depuis les pointages,
/// absences et fériés, corrections, validation journalière et clôture mensuelle (qui verrouille le mois).
/// </summary>
public class PresenceService(ErpDbContext db)
{
    public async Task<ParametresRh> Parametres() => await db.ParametresRh.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresRh();

    public static ReglesPresence Regles(ParametresRh p) => new(p.ToleranceRetardMin, p.ToleranceDepartMin, p.SeuilHeuresSupMin, p.AntiDoublonMin);

    /// <summary>Données de planification chargées une fois pour une période.</summary>
    public class Planif
    {
        public Dictionary<int, HoraireTravail> Horaires = new();
        public Dictionary<int, PlanningType> Plannings = new();
        public Dictionary<(int, DateOnly), AffectationPlanning> Affectations = new();
        public Dictionary<DateOnly, JourFerie> Feries = new();

        public JourPlanifie Prevu(Employe e, DateOnly d)
        {
            if (Affectations.TryGetValue((e.Id, d), out var a)) return new(a.HoraireId, "dynamique");
            if (e.PlanningTypeId is int pid && Plannings.TryGetValue(pid, out var pt))
            {
                var n = PresenceCalculs.JourCycle(pt, d);
                return new(pt.Jours.FirstOrDefault(j => j.Jour == n)?.HoraireId, "fixe");
            }
            return new(null, "aucun");
        }
    }

    public async Task<Planif> ChargerPlanif(DateOnly du, DateOnly au, IReadOnlyCollection<int>? employes = null)
    {
        var p = new Planif
        {
            Horaires = await db.HorairesTravail.AsNoTracking().ToDictionaryAsync(h => h.Id),
            Plannings = await db.PlanningsType.AsNoTracking().Include(x => x.Jours).ToDictionaryAsync(x => x.Id),
            Feries = (await db.JoursFeries.AsNoTracking().Where(f => f.Date >= du && f.Date <= au).ToListAsync()).GroupBy(f => f.Date).ToDictionary(g => g.Key, g => g.First()),
        };
        var aff = db.AffectationsPlanning.AsNoTracking().Where(a => a.Date >= du && a.Date <= au);
        if (employes != null) aff = aff.Where(a => employes.Contains(a.EmployeId));
        foreach (var a in await aff.ToListAsync()) p.Affectations[(a.EmployeId, a.Date)] = a;
        return p;
    }

    /// <summary>Mois clôturé pour ce service (ou pour toute l'entreprise) : la présence n'y est plus modifiable.</summary>
    public async Task<bool> MoisCloture(DateOnly d, int? serviceId) =>
        await db.CloturesPresence.AnyAsync(c => c.Annee == d.Year && c.Mois == d.Month && (c.ServiceId == null || c.ServiceId == serviceId));

    public async Task VerifierOuvert(DateOnly d, int? serviceId)
    {
        if (await MoisCloture(d, serviceId)) throw new ErreurMetier($"La présence de {d:MM/yyyy} est clôturée : rouvrez le mois pour la modifier.");
    }

    /// <summary>
    /// (Re)calcule la présence d'une période. Les journées validées, corrigées à la main (sauf <paramref name="forcer"/>)
    /// ou dans un mois clôturé ne sont pas touchées. Renvoie le nombre de journées calculées.
    /// </summary>
    public async Task<int> Calculer(DateOnly du, DateOnly au, IReadOnlyCollection<int>? employeIds = null, int? serviceId = null, bool forcer = false)
    {
        if (au < du) (du, au) = (au, du);
        if (au.DayNumber - du.DayNumber > 62)
        {
            // Par tranches de deux mois pour limiter la mémoire
            var total = 0;
            for (var d0 = du; d0 <= au; d0 = d0.AddDays(62))
                total += await Calculer(d0, d0.AddDays(61) < au ? d0.AddDays(61) : au, employeIds, serviceId, forcer);
            return total;
        }
        var prm = await Parametres();
        var regles = Regles(prm);
        var q = db.Employes.AsNoTracking().Where(e => e.DateEmbauche <= au && (e.DateSortie == null || e.DateSortie >= du));
        if (employeIds != null) q = q.Where(e => employeIds.Contains(e.Id));
        if (serviceId != null) q = q.Where(e => e.ServiceId == serviceId);
        var employes = await q.ToListAsync();
        if (employes.Count == 0) return 0;
        var ids = employes.Select(e => e.Id).ToList();
        var planif = await ChargerPlanif(du.AddDays(-1), au, ids);
        var clotures = await db.CloturesPresence.AsNoTracking().Where(c => c.Annee * 12 + c.Mois >= du.Year * 12 + du.Month && c.Annee * 12 + c.Mois <= au.Year * 12 + au.Month).ToListAsync();
        var types = await db.TypesAbsence.AsNoTracking().ToDictionaryAsync(t => t.Id);
        var absences = await db.DemandesAbsence.AsNoTracking()
            .Where(a => a.Statut == StatutDemandeAbsence.Approuvee && ids.Contains(a.EmployeId) && a.Du <= au && a.Au >= du).ToListAsync();
        var de = du.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        var a2 = au.AddDays(2).ToDateTime(TimeOnly.MinValue);
        var pointages = (await db.Pointages.AsNoTracking()
                .Where(p => p.EmployeId != null && ids.Contains(p.EmployeId.Value) && !p.Ignore && p.DateHeure >= de && p.DateHeure < a2)
                .Select(p => new { p.Id, EmployeId = p.EmployeId!.Value, p.DateHeure, p.Sens }).ToListAsync())
            .GroupBy(p => p.EmployeId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.DateHeure).Select(x => new PointageCalc(x.Id, x.DateHeure, x.Sens)).ToList());
        var existantes = (await db.PresencesJour.Where(p => ids.Contains(p.EmployeId) && p.Date >= du && p.Date <= au).ToListAsync())
            .ToDictionary(p => (p.EmployeId, p.Date));

        var n = 0;
        foreach (var e in employes)
        {
            var mesPointages = pointages.GetValueOrDefault(e.Id) ?? [];
            var utilises = new HashSet<long>();
            // Pointages déjà rattachés à la nuit de la veille
            var veille = du.AddDays(-1);
            var hVeille = planif.Prevu(e, veille).HoraireId is int hv ? planif.Horaires.GetValueOrDefault(hv) : null;
            if (hVeille?.Nuit == true)
            {
                var (f1, f2) = PresenceCalculs.Fenetre(veille, hVeille);
                foreach (var p in mesPointages.Where(p => p.DateHeure >= f1 && p.DateHeure <= f2)) utilises.Add(p.Id);
            }
            for (var d = du; d <= au; d = d.AddDays(1))
            {
                if (d < e.DateEmbauche || (e.DateSortie != null && d > e.DateSortie)) continue;
                var prevu = planif.Prevu(e, d);
                var h = prevu.HoraireId is int hid ? planif.Horaires.GetValueOrDefault(hid) : null;
                var (w1, w2) = PresenceCalculs.Fenetre(d, h);
                // Sans horaire, la fenêtre s'arrête à la fenêtre du lendemain (pour laisser son entrée au jour suivant)
                if (h == null)
                {
                    var hDem = planif.Prevu(e, d.AddDays(1)).HoraireId is int hd ? planif.Horaires.GetValueOrDefault(hd) : null;
                    if (hDem != null) { var f = PresenceCalculs.Fenetre(d.AddDays(1), hDem).De; if (f < w2) w2 = f; }
                }
                var duJour = mesPointages.Where(p => p.DateHeure >= w1 && p.DateHeure <= w2 && !utilises.Contains(p.Id)).ToList();
                foreach (var p in duJour) utilises.Add(p.Id);

                existantes.TryGetValue((e.Id, d), out var pj);
                var cloture = clotures.Any(c => c.Annee == d.Year && c.Mois == d.Month && (c.ServiceId == null || c.ServiceId == e.ServiceId));
                if (pj != null && (pj.Valide || cloture || (pj.Corrige && !forcer))) continue;
                if (pj == null && cloture) continue;

                var abs = absences.FirstOrDefault(a => a.EmployeId == e.Id && a.Du <= d && a.Au >= d);
                var demi = abs != null && ((abs.Du == d && abs.DebutApresMidi) || (abs.Au == d && abs.FinMatin));
                var ferie = planif.Feries.TryGetValue(d, out var jf) && jf.Chome;
                var r = PresenceCalculs.Calculer(new JourneeCalc(d, h, ferie, abs != null ? types.GetValueOrDefault(abs.TypeAbsenceId) : null, demi, e.DispenseePointage),
                    duJour, regles);
                if (pj == null) { pj = new PresenceJour { EmployeId = e.Id, Date = d }; db.PresencesJour.Add(pj); }
                Appliquer(pj, r);
                pj.ServiceId = e.ServiceId; pj.HoraireId = h?.Id; pj.Corrige = false;
                n++;
            }
        }
        await db.SaveChangesAsync();
        return n;
    }

    static void Appliquer(PresenceJour pj, ResultatJour r)
    {
        pj.Statut = r.Statut; pj.DebutPrevu = r.DebutPrevu; pj.FinPrevue = r.FinPrevue; pj.MinutesPrevues = r.MinutesPrevues;
        pj.Entree = r.Entree; pj.Sortie = r.Sortie; pj.NbPointages = r.NbPointages; pj.MinutesTravaillees = r.MinutesTravaillees;
        pj.RetardMin = r.RetardMin; pj.DepartAnticipeMin = r.DepartAnticipeMin; pj.HeuresSupMin = r.HeuresSupMin; pj.MinutesNuit = r.MinutesNuit;
        pj.TypeAbsenceId = r.TypeAbsenceId; pj.CalculeLe = DateTime.UtcNow;
    }

    /// <summary>Correction manuelle : entrée / sortie, statut ou motif d'absence. La journée n'est plus recalculée automatiquement.</summary>
    public async Task<PresenceJour> Corriger(int id, CorrectionPresence c, string login)
    {
        var pj = await db.PresencesJour.FindAsync(id) ?? throw new ErreurMetier("Journée introuvable.");
        if (pj.Valide) throw new ErreurMetier("Journée validée : annulez la validation pour la corriger.");
        await VerifierOuvert(pj.Date, pj.ServiceId);
        if (c.Entree != null && c.Sortie != null && c.Sortie <= c.Entree) throw new ErreurMetier("La sortie doit suivre l'entrée.");
        var prm = await Parametres();
        var h = pj.HoraireId is int hid ? await db.HorairesTravail.AsNoTracking().FirstOrDefaultAsync(x => x.Id == hid) : null;
        var type = c.TypeAbsenceId is int t ? await db.TypesAbsence.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t) ?? throw new ErreurMetier("Type d'absence inconnu.") : null;
        var ferie = await db.JoursFeries.AnyAsync(f => f.Date == pj.Date && f.Chome);
        var pts = new List<PointageCalc>();
        if (c.Entree != null) pts.Add(new(1, DateTime.SpecifyKind(c.Entree.Value, DateTimeKind.Unspecified), SensPointage.Entree));
        if (c.Sortie != null) pts.Add(new(2, DateTime.SpecifyKind(c.Sortie.Value, DateTimeKind.Unspecified), SensPointage.Sortie));
        var r = PresenceCalculs.Calculer(new JourneeCalc(pj.Date, h, ferie, type, false, false), pts, Regles(prm) with { AntiDoublonMin = 0 });
        Appliquer(pj, r);
        if (c.MinutesTravaillees is int m && m >= 0)
        {
            pj.MinutesTravaillees = m;
            pj.HeuresSupMin = m - pj.MinutesPrevues >= prm.SeuilHeuresSupMin ? m - pj.MinutesPrevues : 0;
        }
        if (c.Statut != null) pj.Statut = c.Statut.Value;
        pj.Corrige = true;
        pj.Commentaire = string.IsNullOrWhiteSpace(c.Commentaire) ? $"Corrigé par {login}" : c.Commentaire.Trim();
        await db.SaveChangesAsync();
        return pj;
    }

    /// <summary>Annule une correction manuelle et recalcule la journée depuis les pointages.</summary>
    public async Task<PresenceJour?> Recalculer(int id)
    {
        var pj = await db.PresencesJour.FindAsync(id) ?? throw new ErreurMetier("Journée introuvable.");
        if (pj.Valide) throw new ErreurMetier("Journée validée : annulez la validation pour la recalculer.");
        await VerifierOuvert(pj.Date, pj.ServiceId);
        pj.Corrige = false; pj.Commentaire = null;
        await db.SaveChangesAsync();
        await Calculer(pj.Date, pj.Date, [pj.EmployeId], forcer: true);
        return await db.PresencesJour.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    }

    /// <summary>Validation journalière (d'un service, d'employés choisis ou de tous) ; les journées incomplètes bloquent sauf <paramref name="forcer"/>.</summary>
    public async Task<int> Valider(DateOnly date, int? serviceId, List<int>? ids, bool valider, bool forcer, string login)
    {
        await VerifierOuvert(date, serviceId);
        if (valider) await Calculer(date, date, serviceId: serviceId);
        var q = db.PresencesJour.Where(p => p.Date == date);
        if (serviceId != null) q = q.Where(p => p.ServiceId == serviceId);
        if (ids is { Count: > 0 }) q = q.Where(p => ids.Contains(p.Id));
        var lignes = await q.ToListAsync();
        if (valider && !forcer)
        {
            var inc = lignes.Count(p => p.Statut == StatutPresence.Incomplet && !p.Valide);
            if (inc > 0) throw new ErreurMetier($"{inc} journée(s) incomplète(s) (entrée ou sortie manquante) : corrigez-les ou validez en forçant.");
        }
        foreach (var p in lignes)
        {
            p.Valide = valider;
            p.ValidePar = valider ? login : null;
            p.ValideLe = valider ? DateTime.UtcNow : null;
        }
        await db.SaveChangesAsync();
        return lignes.Count;
    }

    /// <summary>Clôture mensuelle : calcule les journées restantes, les valide et verrouille le mois (pour un service ou toute l'entreprise).</summary>
    public async Task<ClotureMoisPresence> Cloturer(int annee, int mois, int? serviceId, bool forcer, string? commentaire, string login)
    {
        if (mois is < 1 or > 12) throw new ErreurMetier("Mois invalide.");
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        if (au >= DateOnly.FromDateTime(DateTime.Today) && !forcer) throw new ErreurMetier("Le mois n'est pas terminé : clôture possible en forçant.");
        if (await MoisCloture(du, serviceId)) throw new ErreurMetier("Mois déjà clôturé.");
        await Calculer(du, au, serviceId: serviceId);
        var q = db.PresencesJour.Where(p => p.Date >= du && p.Date <= au);
        if (serviceId != null) q = q.Where(p => p.ServiceId == serviceId);
        var lignes = await q.ToListAsync();
        var inc = lignes.Count(p => p.Statut == StatutPresence.Incomplet && !p.Valide);
        if (inc > 0 && !forcer) throw new ErreurMetier($"{inc} journée(s) incomplète(s) dans le mois : corrigez-les ou clôturez en forçant.");
        foreach (var p in lignes.Where(p => !p.Valide)) { p.Valide = true; p.ValidePar = login; p.ValideLe = DateTime.UtcNow; }
        var c = new ClotureMoisPresence { Annee = annee, Mois = mois, ServiceId = serviceId, Utilisateur = login, Commentaire = commentaire };
        db.CloturesPresence.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    public async Task Rouvrir(int clotureId)
    {
        var c = await db.CloturesPresence.FindAsync(clotureId) ?? throw new ErreurMetier("Clôture introuvable.");
        db.CloturesPresence.Remove(c);
        await db.SaveChangesAsync();
    }

    /// <summary>Synthèse mensuelle par employé (base de la paie).</summary>
    public async Task<List<object>> Rapport(int annee, int mois, int? serviceId, int? employeId)
    {
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var q = db.PresencesJour.AsNoTracking().Where(p => p.Date >= du && p.Date <= au);
        if (serviceId != null) q = q.Where(p => p.ServiceId == serviceId);
        if (employeId != null) q = q.Where(p => p.EmployeId == employeId);
        var lignes = await q.ToListAsync();
        var ids = lignes.Select(l => l.EmployeId).Distinct().ToList();
        var emp = await db.Employes.AsNoTracking().Include(e => e.Service).Include(e => e.Fonction).Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        var types = await db.TypesAbsence.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code);
        return lignes.GroupBy(l => l.EmployeId).Where(g => emp.ContainsKey(g.Key)).OrderBy(g => emp[g.Key].Nom).ThenBy(g => emp[g.Key].Prenom).Select(g =>
        {
            var e = emp[g.Key];
            var l = g.ToList();
            bool Pr(PresenceJour p) => p.Statut is StatutPresence.Present or StatutPresence.Retard or StatutPresence.Incomplet or StatutPresence.NonPlanifie;
            return (object)new
            {
                EmployeId = e.Id, e.Matricule, Nom = e.NomComplet, Service = e.Service?.Libelle, Fonction = e.Fonction?.Libelle,
                JoursPrevus = l.Count(p => p.MinutesPrevues > 0 || p.Statut is StatutPresence.Conge or StatutPresence.Absence),
                JoursPresents = l.Count(Pr),
                JoursAbsents = l.Count(p => p.Statut == StatutPresence.Absent),
                JoursConges = l.Where(p => p.Statut == StatutPresence.Conge).Count(),
                JoursAbsences = l.Count(p => p.Statut == StatutPresence.Absence),
                JoursFeries = l.Count(p => p.Statut == StatutPresence.Ferie),
                JoursRepos = l.Count(p => p.Statut == StatutPresence.Repos),
                Incomplets = l.Count(p => p.Statut == StatutPresence.Incomplet),
                NbRetards = l.Count(p => p.RetardMin > 0),
                MinutesRetard = l.Sum(p => p.RetardMin),
                MinutesDepartAnticipe = l.Sum(p => p.DepartAnticipeMin),
                MinutesPrevues = l.Sum(p => p.MinutesPrevues),
                MinutesTravaillees = l.Sum(p => p.MinutesTravaillees),
                MinutesSup = l.Sum(p => p.HeuresSupMin),
                MinutesNuit = l.Sum(p => p.MinutesNuit),
                MinutesFerieTravaille = l.Where(p => p.Statut == StatutPresence.NonPlanifie && p.HoraireId == null).Sum(p => p.MinutesTravaillees),
                ParType = l.Where(p => p.TypeAbsenceId != null).GroupBy(p => types.GetValueOrDefault(p.TypeAbsenceId!.Value, "?")).ToDictionary(x => x.Key, x => x.Count()),
                JoursValides = l.Count(p => p.Valide),
                Jours = l.Count,
            };
        }).ToList();
    }
}
