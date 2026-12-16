using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record JourPlanningSaisie(int Jour, int? HoraireId);
public record PlanningTypeSaisie(string Code, string Libelle, bool Rotation, int DureeCycle, DateOnly? DateReference, bool Actif, List<JourPlanningSaisie> Jours);
public record AffectationSaisie(int EmployeId, DateOnly Date, int? HoraireId, bool Supprimer = false, string? Note = null);
public record ApplicationPlanning(List<int> EmployeIds, DateOnly Du, DateOnly Au, int? PlanningTypeId, int? HoraireId, bool Fixe, bool Remplacer, bool Repos = false);
public record PointeuseSaisie(string Libelle, TypePointeuse Type, string? Marque, string? Modele, string? NumeroSerie, string? AdresseIp, int Port,
    string? Utilisateur, string? MotDePasse, int? ServiceId, string? SensFixe, int DecalageHoraireMin, bool Actif);
public record PointageManuel(int EmployeId, DateTime DateHeure, SensPointage Sens, string Motif);
public record ImportPointages(int? PointeuseId, string Contenu, bool RespecterSens);
public record Rattachement(string Code, int EmployeId);
public record ValidationJour(DateOnly Date, int? ServiceId, List<int>? Ids, bool Forcer = false);
public record ClotureMoisSaisie(int Annee, int Mois, int? ServiceId, bool Forcer, string? Commentaire);
public record CalculSaisie(DateOnly Du, DateOnly Au, int? ServiceId, int? EmployeId, bool Forcer = false);
public record CollecteSaisie(DateTime? Du, DateTime? Au);
public record DecisionAbsence(string? Reponse, bool Forcer = false);

/// <summary>Horaires, plannings types (fixes ou en rotation), planning dynamique daté et fériés.</summary>
[ApiController]
[Route("api/rh/planning")]
[Module(Modules.RhPresence)]
public class RhPlanningController(ErpDbContext db, PresenceService presence) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    // ------------------------------------------------------------------ Horaires
    [HttpGet("horaires"), LectureLibre]
    public async Task<object> Horaires() => (await db.HorairesTravail.AsNoTracking().OrderByDescending(h => h.Actif).ThenBy(h => h.Debut).ToListAsync())
        .Select(h => new { h.Id, h.Code, h.Libelle, h.Debut, h.Fin, h.PauseMin, h.Debut2, h.Fin2, h.ToleranceRetardMin, h.ToleranceDepartMin, h.AvantDebutMin, h.ApresFinMin, h.Couleur, h.Actif, h.Nuit, h.DureeMin });

    [HttpPost("horaires")]
    public async Task<HoraireTravail> CreerHoraire(HoraireTravail s) => await EnregistrerHoraire(new HoraireTravail(), s, true);

    [HttpPut("horaires/{id:int}")]
    public async Task<HoraireTravail> ModifierHoraire(int id, HoraireTravail s) =>
        await EnregistrerHoraire(await db.HorairesTravail.FindAsync(id) ?? throw new ErreurMetier("Horaire introuvable."), s, false);

    async Task<HoraireTravail> EnregistrerHoraire(HoraireTravail h, HoraireTravail s, bool nouveau)
    {
        if (string.IsNullOrWhiteSpace(s.Code) || string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Code et libellé obligatoires.");
        if (s.Debut == s.Fin) throw new ErreurMetier("Début et fin identiques.");
        if ((s.Debut2 == null) != (s.Fin2 == null)) throw new ErreurMetier("Horaire coupé : renseignez le début et la fin de la seconde période.");
        if (s.Debut2 != null && (s.Debut2 <= s.Fin || s.Fin2 <= s.Debut2)) throw new ErreurMetier("Horaire coupé : la seconde période doit suivre la première, le même jour.");
        if (s.PauseMin < 0 || s.AvantDebutMin < 0 || s.ApresFinMin < 0) throw new ErreurMetier("Valeurs négatives interdites.");
        if (s.DureeMin <= 0) throw new ErreurMetier("La pause dépasse la durée de l'horaire.");
        if (await db.HorairesTravail.AnyAsync(x => x.Code == s.Code.Trim() && x.Id != h.Id)) throw new ErreurMetier($"Le code {s.Code} existe déjà.");
        h.Code = s.Code.Trim(); h.Libelle = s.Libelle.Trim(); h.Debut = s.Debut; h.Fin = s.Fin; h.PauseMin = s.Debut2 != null ? 0 : s.PauseMin;
        h.Debut2 = s.Debut2; h.Fin2 = s.Fin2; h.ToleranceRetardMin = s.ToleranceRetardMin; h.ToleranceDepartMin = s.ToleranceDepartMin;
        h.AvantDebutMin = s.AvantDebutMin; h.ApresFinMin = s.ApresFinMin; h.Couleur = string.IsNullOrWhiteSpace(s.Couleur) ? "#2f6f9f" : s.Couleur; h.Actif = s.Actif;
        if (nouveau) db.HorairesTravail.Add(h);
        await db.SaveChangesAsync();
        return h;
    }

    [HttpDelete("horaires/{id:int}")]
    public async Task<IActionResult> SupprimerHoraire(int id)
    {
        if (await db.JoursPlanningType.AnyAsync(j => j.HoraireId == id) || await db.AffectationsPlanning.AnyAsync(a => a.HoraireId == id) || await db.PresencesJour.AnyAsync(p => p.HoraireId == id))
            throw new ErreurMetier("Horaire utilisé par un planning ou une présence : désactivez-le plutôt.");
        db.HorairesTravail.Remove(await db.HorairesTravail.FindAsync(id) ?? throw new ErreurMetier("Horaire introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Plannings types
    [HttpGet("types"), LectureLibre]
    public async Task<object> Types() => await db.PlanningsType.AsNoTracking().Include(p => p.Jours).OrderByDescending(p => p.Actif).ThenBy(p => p.Code)
        .Select(p => new { p.Id, p.Code, p.Libelle, p.Rotation, p.DureeCycle, p.DateReference, p.Actif, Jours = p.Jours.OrderBy(j => j.Jour).Select(j => new { j.Jour, j.HoraireId }),
            NbEmployes = db.Employes.Count(e => e.PlanningTypeId == p.Id && e.Statut != StatutEmploye.Sorti) }).ToListAsync();

    [HttpPost("types")]
    public async Task<PlanningType> CreerType(PlanningTypeSaisie s) => await EnregistrerType(null, s);

    [HttpPut("types/{id:int}")]
    public async Task<PlanningType> ModifierType(int id, PlanningTypeSaisie s) => await EnregistrerType(id, s);

    async Task<PlanningType> EnregistrerType(int? id, PlanningTypeSaisie s)
    {
        if (string.IsNullOrWhiteSpace(s.Code) || string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Code et libellé obligatoires.");
        var cycle = s.Rotation ? s.DureeCycle : 7;
        if (cycle is < 1 or > 62) throw new ErreurMetier("Cycle de 1 à 62 jours.");
        if (s.Rotation && s.DateReference == null) throw new ErreurMetier("Rotation : indiquez la date du jour 1 du cycle.");
        if (await db.PlanningsType.AnyAsync(x => x.Code == s.Code.Trim() && x.Id != (id ?? 0))) throw new ErreurMetier($"Le code {s.Code} existe déjà.");
        var horaires = await db.HorairesTravail.Select(h => h.Id).ToListAsync();
        if (s.Jours.Any(j => j.HoraireId != null && !horaires.Contains(j.HoraireId.Value))) throw new ErreurMetier("Horaire inconnu.");
        var p = id == null ? new PlanningType() : await db.PlanningsType.Include(x => x.Jours).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Planning introuvable.");
        p.Code = s.Code.Trim(); p.Libelle = s.Libelle.Trim(); p.Rotation = s.Rotation; p.DureeCycle = cycle; p.DateReference = s.Rotation ? s.DateReference : null; p.Actif = s.Actif;
        db.JoursPlanningType.RemoveRange(p.Jours);
        p.Jours = s.Jours.Where(j => j.Jour >= 0 && j.Jour < cycle).GroupBy(j => j.Jour).Select(g => new JourPlanningType { Jour = g.Key, HoraireId = g.First().HoraireId }).ToList();
        if (id == null) db.PlanningsType.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    [HttpDelete("types/{id:int}")]
    public async Task<IActionResult> SupprimerType(int id)
    {
        if (await db.Employes.AnyAsync(e => e.PlanningTypeId == id)) throw new ErreurMetier("Planning attribué à des employés : changez-les d'abord ou désactivez-le.");
        db.PlanningsType.Remove(await db.PlanningsType.Include(x => x.Jours).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Planning introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Grille du planning
    /// <summary>Grille employés × jours : horaire prévu (fixe ou dynamique), absences approuvées et fériés.</summary>
    [HttpGet("grille")]
    public async Task<object> Grille(DateOnly du, DateOnly au, int? serviceId, string? q)
    {
        if (au < du || au.DayNumber - du.DayNumber > 62) throw new ErreurMetier("Période de 1 à 62 jours.");
        var e = db.Employes.AsNoTracking().Include(x => x.Service).Where(x => x.DateEmbauche <= au && (x.DateSortie == null || x.DateSortie >= du));
        if (serviceId != null) e = e.Where(x => x.ServiceId == serviceId);
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); e = e.Where(x => x.Nom.ToLower().Contains(t) || x.Prenom.ToLower().Contains(t) || x.Matricule.ToLower().Contains(t)); }
        var employes = await e.OrderBy(x => x.Service!.Libelle).ThenBy(x => x.Nom).ToListAsync();
        var ids = employes.Select(x => x.Id).ToList();
        var planif = await presence.ChargerPlanif(du, au, ids);
        var absences = await db.DemandesAbsence.AsNoTracking().Include(a => a.TypeAbsence).Where(a => ids.Contains(a.EmployeId) && a.Du <= au && a.Au >= du &&
            (a.Statut == StatutDemandeAbsence.Approuvee || a.Statut == StatutDemandeAbsence.Demandee)).ToListAsync();
        var jours = Enumerable.Range(0, au.DayNumber - du.DayNumber + 1).Select(i => du.AddDays(i)).ToList();
        return new
        {
            Jours = jours.Select(d => new { Date = d, Ferie = planif.Feries.GetValueOrDefault(d)?.Libelle }),
            Employes = employes.Select(x => new
            {
                x.Id, x.Matricule, Nom = x.NomComplet, Service = x.Service?.Libelle, x.PlanningTypeId,
                Cases = jours.Select(d =>
                {
                    var p = planif.Prevu(x, d);
                    var a = absences.FirstOrDefault(a => a.EmployeId == x.Id && a.Du <= d && a.Au >= d);
                    return new { p.HoraireId, p.Source, Absence = a?.TypeAbsence?.Code, AbsenceCouleur = a?.TypeAbsence?.Couleur, AbsenceApprouvee = a?.Statut == StatutDemandeAbsence.Approuvee,
                        Hors = d < x.DateEmbauche || (x.DateSortie != null && d > x.DateSortie) };
                }),
            }),
        };
    }

    /// <summary>Planning dynamique : affectations datées (un horaire, repos, ou retour au planning fixe avec « supprimer »).</summary>
    [HttpPost("affectations")]
    public async Task<object> Affecter(List<AffectationSaisie> liste)
    {
        if (liste.Count == 0) return new { n = 0 };
        if (liste.Count > 5000) throw new ErreurMetier("Trop d'affectations en une fois.");
        var ids = liste.Select(l => l.EmployeId).Distinct().ToList();
        var emp = await db.Employes.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        foreach (var m in liste.Select(l => (l.Date.Year, l.Date.Month, emp.GetValueOrDefault(l.EmployeId)?.ServiceId)).Distinct())
            await presence.VerifierOuvert(new DateOnly(m.Year, m.Month, 1), m.ServiceId);
        var du = liste.Min(l => l.Date); var au = liste.Max(l => l.Date);
        var existantes = (await db.AffectationsPlanning.Where(a => ids.Contains(a.EmployeId) && a.Date >= du && a.Date <= au).ToListAsync()).ToDictionary(a => (a.EmployeId, a.Date));
        foreach (var l in liste)
        {
            if (!emp.ContainsKey(l.EmployeId)) throw new ErreurMetier("Employé introuvable.");
            existantes.TryGetValue((l.EmployeId, l.Date), out var a);
            if (l.Supprimer) { if (a != null) { db.AffectationsPlanning.Remove(a); existantes.Remove((l.EmployeId, l.Date)); } continue; }
            if (a == null) { a = new AffectationPlanning { EmployeId = l.EmployeId, Date = l.Date }; db.AffectationsPlanning.Add(a); existantes[(l.EmployeId, l.Date)] = a; }
            a.HoraireId = l.HoraireId; a.Note = l.Note; a.Utilisateur = Login;
        }
        await db.SaveChangesAsync();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        if (du <= auj) { try { await presence.Calculer(du, au < auj ? au : auj, ids); } catch (ErreurMetier) { } }
        return new { n = liste.Count };
    }

    /// <summary>
    /// Application en masse : planning type attribué aux employés (fixe), ou génération d'affectations datées sur la période
    /// depuis un planning type, un horaire unique ou du repos (dynamique).
    /// </summary>
    [HttpPost("appliquer")]
    public async Task<object> Appliquer(ApplicationPlanning a)
    {
        if (a.EmployeIds.Count == 0) throw new ErreurMetier("Choisissez au moins un employé.");
        var employes = await db.Employes.Where(e => a.EmployeIds.Contains(e.Id)).ToListAsync();
        if (a.Fixe)
        {
            if (a.PlanningTypeId is not int pid || !await db.PlanningsType.AnyAsync(p => p.Id == pid)) throw new ErreurMetier("Choisissez un planning type.");
            foreach (var e in employes) e.PlanningTypeId = pid;
            if (a.Remplacer)
                db.AffectationsPlanning.RemoveRange(await db.AffectationsPlanning.Where(x => a.EmployeIds.Contains(x.EmployeId) && x.Date >= a.Du && x.Date <= a.Au).ToListAsync());
            await db.SaveChangesAsync();
            var auj = DateOnly.FromDateTime(DateTime.Today);
            if (a.Du <= auj) { try { await presence.Calculer(a.Du, a.Au < auj ? a.Au : auj, a.EmployeIds); } catch (ErreurMetier) { } }
            return new { n = employes.Count };
        }
        if (a.Au < a.Du || a.Au.DayNumber - a.Du.DayNumber > 366) throw new ErreurMetier("Période de 1 à 366 jours.");
        var pt = a.PlanningTypeId is int id ? await db.PlanningsType.AsNoTracking().Include(p => p.Jours).FirstOrDefaultAsync(p => p.Id == id) : null;
        if (pt == null && a.HoraireId == null && !a.Repos) throw new ErreurMetier("Choisissez un planning type, un horaire ou le repos.");
        var feries = await db.JoursFeries.AsNoTracking().Where(f => f.Chome && f.Date >= a.Du && f.Date <= a.Au).Select(f => f.Date).ToListAsync();
        var liste = new List<AffectationSaisie>();
        var existantes = a.Remplacer ? [] : (await db.AffectationsPlanning.AsNoTracking().Where(x => a.EmployeIds.Contains(x.EmployeId) && x.Date >= a.Du && x.Date <= a.Au)
            .Select(x => new { x.EmployeId, x.Date }).ToListAsync()).Select(x => (x.EmployeId, x.Date)).ToHashSet();
        foreach (var e in employes)
            for (var d = a.Du; d <= a.Au; d = d.AddDays(1))
            {
                if (existantes.Contains((e.Id, d))) continue;
                int? h = a.Repos ? null : pt != null ? pt.Jours.FirstOrDefault(j => j.Jour == PresenceCalculs.JourCycle(pt, d))?.HoraireId : a.HoraireId;
                if (h != null && feries.Contains(d) && pt != null) h = null;
                liste.Add(new AffectationSaisie(e.Id, d, h));
            }
        return await Affecter(liste);
    }
}

/// <summary>Pointeuses (ZKTeco ADMS, Hikvision ISAPI, API générique, fichier) et pointages.</summary>
[ApiController]
[Route("api/rh/pointeuses")]
[Module(Modules.RhPresence)]
public class PointeusesController(ErpDbContext db, PointeuseService service, Secrets secrets) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpGet]
    public async Task<object> Liste() => await db.Pointeuses.AsNoTracking().OrderBy(p => p.Libelle).Select(p => new
    {
        p.Id, p.Libelle, p.Type, p.Marque, p.Modele, p.NumeroSerie, p.AdresseIp, p.Port, p.Utilisateur, MotDePasseEnregistre = p.MotDePasse != null && p.MotDePasse != "",
        p.Jeton, p.ServiceId, p.SensFixe, p.DecalageHoraireMin, p.Actif, p.DernierContact, p.DerniereCollecte, p.DernierPointageRecu, p.DernierMessage, p.Firmware,
        p.NbUtilisateurs, p.NbPointages,
        CommandesEnAttente = db.CommandesPointeuse.Count(c => c.PointeuseId == p.Id && c.AcquitteeLe == null),
    }).ToListAsync();

    [HttpPost]
    public async Task<object> Creer(PointeuseSaisie s) => await Enregistrer(new Pointeuse(), s, true);

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, PointeuseSaisie s) => await Enregistrer(await db.Pointeuses.FindAsync(id) ?? throw new ErreurMetier("Pointeuse introuvable."), s, false);

    async Task<object> Enregistrer(Pointeuse p, PointeuseSaisie s, bool nouveau)
    {
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Libellé obligatoire.");
        if (s.Type == TypePointeuse.ZktecoAdms && string.IsNullOrWhiteSpace(s.NumeroSerie)) throw new ErreurMetier("Numéro de série (SN) obligatoire : il identifie la pointeuse quand elle se connecte.");
        if (s.Type == TypePointeuse.Hikvision && string.IsNullOrWhiteSpace(s.AdresseIp)) throw new ErreurMetier("Adresse IP obligatoire pour une pointeuse interrogée par l'ERP.");
        if (!string.IsNullOrWhiteSpace(s.NumeroSerie) && await db.Pointeuses.AnyAsync(x => x.NumeroSerie == s.NumeroSerie.Trim() && x.Id != p.Id))
            throw new ErreurMetier("Une autre pointeuse a déjà ce numéro de série.");
        if (s.SensFixe is not (null or "" or "Entree" or "Sortie" or "Appareil")) throw new ErreurMetier("Sens invalide.");
        p.Libelle = s.Libelle.Trim(); p.Type = s.Type; p.Marque = s.Marque; p.Modele = s.Modele; p.NumeroSerie = s.NumeroSerie?.Trim();
        p.AdresseIp = s.AdresseIp?.Trim(); p.Port = s.Port <= 0 ? 80 : s.Port; p.Utilisateur = s.Utilisateur; p.ServiceId = s.ServiceId;
        p.SensFixe = string.IsNullOrWhiteSpace(s.SensFixe) ? null : s.SensFixe; p.DecalageHoraireMin = s.DecalageHoraireMin; p.Actif = s.Actif;
        if (!string.IsNullOrEmpty(s.MotDePasse)) p.MotDePasse = secrets.Chiffrer(s.MotDePasse);
        if (p.Type == TypePointeuse.ApiGenerique && string.IsNullOrEmpty(p.Jeton)) p.Jeton = PointeuseService.NouveauJeton();
        if (nouveau) db.Pointeuses.Add(p);
        await db.SaveChangesAsync();
        return new { p.Id };
    }

    [HttpPost("{id:int}/jeton")]
    public async Task<object> NouveauJeton(int id)
    {
        var p = await db.Pointeuses.FindAsync(id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        p.Jeton = PointeuseService.NouveauJeton();
        await db.SaveChangesAsync();
        return new { p.Jeton };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var p = await db.Pointeuses.FindAsync(id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        if (await db.Pointages.AnyAsync(x => x.PointeuseId == id)) throw new ErreurMetier("Des pointages viennent de cette pointeuse : désactivez-la plutôt.");
        db.CommandesPointeuse.RemoveRange(await db.CommandesPointeuse.Where(c => c.PointeuseId == id).ToListAsync());
        db.Pointeuses.Remove(p);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/tester")]
    public async Task<object> Tester(int id)
    {
        try { return new { message = await service.Tester(id) }; }
        catch (HttpRequestException ex) { throw new ErreurMetier("Pointeuse injoignable : " + ex.Message); }
        catch (TaskCanceledException) { throw new ErreurMetier("Pointeuse injoignable (délai dépassé) : vérifiez l'adresse IP, le port et le réseau."); }
    }

    [HttpPost("{id:int}/envoyer-employes")]
    public async Task<object> EnvoyerEmployes(int id, bool retirerSortis = false)
    {
        try { return new { message = await service.EnvoyerEmployes(id, retirerSortis) }; }
        catch (HttpRequestException ex) { throw new ErreurMetier("Pointeuse injoignable : " + ex.Message); }
        catch (TaskCanceledException) { throw new ErreurMetier("Pointeuse injoignable (délai dépassé)."); }
    }

    [HttpPost("{id:int}/collecter")]
    public async Task<ResultatCollecte> Collecter(int id, CollecteSaisie s)
    {
        try { return await service.Collecter(id, s.Du, s.Au); }
        catch (HttpRequestException ex) { throw new ErreurMetier("Pointeuse injoignable : " + ex.Message); }
        catch (TaskCanceledException) { throw new ErreurMetier("Pointeuse injoignable (délai dépassé)."); }
    }

    [HttpPost("{id:int}/commande")]
    public async Task<object> Commande(int id, [FromQuery] string commande)
    {
        var p = await db.Pointeuses.FindAsync(id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        if (p.Type != TypePointeuse.ZktecoAdms) throw new ErreurMetier("Commandes disponibles pour les pointeuses ADMS.");
        var cmd = commande switch
        {
            "redemarrer" => "REBOOT", "info" => "INFO", "heure" => $"SET OPTION DateTime={DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            "effacer-pointages" => "CLEAR LOG", _ => throw new ErreurMetier("Commande inconnue."),
        };
        db.CommandesPointeuse.Add(new CommandePointeuse { PointeuseId = id, Commande = cmd });
        await db.SaveChangesAsync();
        return new { message = "Commande en file : la pointeuse l'exécute à sa prochaine connexion." };
    }

    [HttpGet("{id:int}/commandes")]
    public async Task<object> Commandes(int id) => await db.CommandesPointeuse.AsNoTracking().Where(c => c.PointeuseId == id).OrderByDescending(c => c.Id).Take(100).ToListAsync();

    [HttpDelete("{id:int}/commandes")]
    public async Task<object> ViderCommandes(int id) =>
        new { n = await db.CommandesPointeuse.Where(c => c.PointeuseId == id && c.AcquitteeLe == null).ExecuteDeleteAsync() };

    // ------------------------------------------------------------------ Pointages
    [HttpGet("pointages")]
    public async Task<object> Pointages(DateOnly? du, DateOnly? au, int? employeId, int? pointeuseId, int? serviceId, bool nonReconnus = false, int page = 1, int taille = 100)
    {
        var d1 = (du ?? DateOnly.FromDateTime(DateTime.Today).AddDays(-7)).ToDateTime(TimeOnly.MinValue);
        var d2 = (au ?? DateOnly.FromDateTime(DateTime.Today)).AddDays(1).ToDateTime(TimeOnly.MinValue);
        var q = db.Pointages.AsNoTracking().Where(p => p.DateHeure >= d1 && p.DateHeure < d2);
        if (employeId != null) q = q.Where(p => p.EmployeId == employeId);
        if (pointeuseId != null) q = q.Where(p => p.PointeuseId == pointeuseId);
        if (serviceId != null) q = q.Where(p => db.Employes.Any(e => e.Id == p.EmployeId && e.ServiceId == serviceId));
        if (nonReconnus) q = q.Where(p => p.EmployeId == null);
        taille = Math.Clamp(taille, 10, 500);
        var total = await q.CountAsync();
        var lignes = await q.OrderByDescending(p => p.DateHeure).Skip((Math.Max(1, page) - 1) * Math.Clamp(taille, 1, 2000)).Take(Math.Clamp(taille, 1, 2000)).Select(p => new
        {
            p.Id, p.EmployeId, Employe = db.Employes.Where(e => e.Id == p.EmployeId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefault(),
            p.Code, p.DateHeure, p.Sens, p.Source, p.PointeuseId, Pointeuse = db.Pointeuses.Where(x => x.Id == p.PointeuseId).Select(x => x.Libelle).FirstOrDefault(),
            p.Verification, p.Ignore, p.Motif, p.Utilisateur, p.RecuLe,
        }).ToListAsync();
        return new { total, lignes };
    }

    [HttpGet("pointages/non-reconnus")]
    public async Task<object> NonReconnus() => await db.Pointages.AsNoTracking().Where(p => p.EmployeId == null && !p.Ignore)
        .GroupBy(p => p.Code).Select(g => new { Code = g.Key, Nb = g.Count(), Premier = g.Min(x => x.DateHeure), Dernier = g.Max(x => x.DateHeure) }).OrderByDescending(x => x.Nb).ToListAsync();

    [HttpPost("pointages/rattacher")]
    public async Task<object> Rattacher(Rattachement r) => new { n = await service.Rattacher(r.Code.Trim(), r.EmployeId) };

    [HttpPost("pointages")]
    public async Task<ResultatCollecte> AjouterManuel(PointageManuel s)
    {
        if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Motif obligatoire pour un pointage manuel.");
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.EmployeId) ?? throw new ErreurMetier("Employé introuvable.");
        if (s.DateHeure > DateTime.Now.AddMinutes(5)) throw new ErreurMetier("Pointage dans le futur.");
        var code = e.CodePointeuse ?? e.Matricule;
        var r = await service.Recevoir(null, [new PointageRecu(code, s.DateHeure, s.Sens, "Manuel")], SourcePointage.Manuel, Login);
        if (r.Nouveaux == 1)
        {
            var dh = DateTime.SpecifyKind(new DateTime(s.DateHeure.Year, s.DateHeure.Month, s.DateHeure.Day, s.DateHeure.Hour, s.DateHeure.Minute, s.DateHeure.Second), DateTimeKind.Unspecified);
            var p = await db.Pointages.FirstAsync(x => x.Code == code && x.DateHeure == dh);
            p.Motif = s.Motif.Trim(); p.EmployeId = e.Id;
            await db.SaveChangesAsync();
        }
        return r;
    }

    /// <summary>Ignorer / reprendre un pointage (badge par erreur) ; la présence du jour est recalculée.</summary>
    [HttpPut("pointages/{id:int}/ignorer")]
    public async Task<object> Ignorer(int id, bool ignore = true, string? motif = null)
    {
        var p = await db.Pointages.FindAsync(id) ?? throw new ErreurMetier("Pointage introuvable.");
        p.Ignore = ignore; p.Motif = motif ?? p.Motif; p.Utilisateur = Login;
        await db.SaveChangesAsync();
        await service.RecalculerPour([p]);
        return new { p.Id, p.Ignore };
    }

    [HttpDelete("pointages/{id:int}")]
    public async Task<IActionResult> SupprimerPointage(int id)
    {
        var p = await db.Pointages.FindAsync(id) ?? throw new ErreurMetier("Pointage introuvable.");
        if (p.Source != SourcePointage.Manuel) throw new ErreurMetier("Seul un pointage manuel se supprime ; ignorez plutôt un pointage d'appareil (il reste tracé).");
        db.Pointages.Remove(p);
        await db.SaveChangesAsync();
        await service.RecalculerPour([p]);
        return NoContent();
    }

    [HttpPost("pointages/import"), RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<ResultatCollecte> Importer(ImportPointages s) => await service.Importer(s.PointeuseId, s.Contenu ?? "", s.RespecterSens, Login);
}

/// <summary>Présence : calcul, journal du jour par service, fiche mensuelle par employé, corrections, validation journalière et clôture mensuelle.</summary>
[ApiController]
[Route("api/rh/presence")]
[Module(Modules.RhPresence)]
public class RhPresenceController(ErpDbContext db, PresenceService presence) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpPost("calculer"), Droit(ActionDroit.Modifier)]
    public async Task<object> Calculer(CalculSaisie s) =>
        new { n = await presence.Calculer(s.Du, s.Au, s.EmployeId is int e ? [e] : null, s.ServiceId, s.Forcer) };

    /// <summary>Journal d'un jour (ou d'une période courte) : une ligne par employé et par jour, recalculée si non validée.</summary>
    [HttpGet("journal")]
    public async Task<object> Journal(DateOnly du, DateOnly? au, int? serviceId, int? employeId, StatutPresence? statut)
    {
        var fin = au ?? du;
        if (fin < du || fin.DayNumber - du.DayNumber > 62) throw new ErreurMetier("Période de 1 à 62 jours.");
        var auj = DateOnly.FromDateTime(DateTime.Today);
        if (du <= auj) { try { await presence.Calculer(du, fin < auj ? fin : auj, employeId is int x ? [x] : null, serviceId); } catch (ErreurMetier) { } }
        var q = db.PresencesJour.AsNoTracking().Where(p => p.Date >= du && p.Date <= fin);
        if (serviceId != null) q = q.Where(p => p.ServiceId == serviceId);
        if (employeId != null) q = q.Where(p => p.EmployeId == employeId);
        if (statut != null) q = q.Where(p => p.Statut == statut);
        var lignes = await q.OrderBy(p => p.Date).ToListAsync();
        var ids = lignes.Select(l => l.EmployeId).Distinct().ToList();
        var emp = await db.Employes.AsNoTracking().Include(e => e.Service).Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, e.Matricule, e.Prenom, e.Nom, Service = e.Service != null ? e.Service.Libelle : null }).ToDictionaryAsync(e => e.Id);
        var horaires = await db.HorairesTravail.AsNoTracking().ToDictionaryAsync(h => h.Id, h => new { h.Code, h.Couleur });
        var types = await db.TypesAbsence.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Libelle);
        var clotures = await db.CloturesPresence.AsNoTracking().Where(c => c.Annee * 12 + c.Mois >= du.Year * 12 + du.Month && c.Annee * 12 + c.Mois <= fin.Year * 12 + fin.Month).ToListAsync();
        return new
        {
            Clotures = clotures,
            Lignes = lignes.Where(l => emp.ContainsKey(l.EmployeId)).OrderBy(l => l.Date).ThenBy(l => emp[l.EmployeId].Service).ThenBy(l => emp[l.EmployeId].Nom).Select(l => new
            {
                l.Id, l.EmployeId, emp[l.EmployeId].Matricule, Nom = $"{emp[l.EmployeId].Prenom} {emp[l.EmployeId].Nom}", emp[l.EmployeId].Service, l.Date,
                l.HoraireId, Horaire = l.HoraireId is int h ? horaires.GetValueOrDefault(h)?.Code : null, Couleur = l.HoraireId is int h2 ? horaires.GetValueOrDefault(h2)?.Couleur : null,
                l.DebutPrevu, l.FinPrevue, l.MinutesPrevues, l.Entree, l.Sortie, l.NbPointages, l.MinutesTravaillees, l.RetardMin, l.DepartAnticipeMin,
                l.HeuresSupMin, l.MinutesNuit, l.Statut, l.TypeAbsenceId, Absence = l.TypeAbsenceId is int t ? types.GetValueOrDefault(t) : null,
                l.Corrige, l.Commentaire, l.Valide, l.ValidePar, l.ValideLe,
            }),
        };
    }

    /// <summary>Pointages bruts d'un employé pour un jour (détail d'une ligne de présence).</summary>
    [HttpGet("{id:int}/pointages")]
    public async Task<object> PointagesJour(int id)
    {
        var pj = await db.PresencesJour.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) ?? throw new ErreurMetier("Journée introuvable.");
        var h = pj.HoraireId is int hid ? await db.HorairesTravail.AsNoTracking().FirstOrDefaultAsync(x => x.Id == hid) : null;
        var (de, a) = PresenceCalculs.Fenetre(pj.Date, h);
        return await db.Pointages.AsNoTracking().Where(p => p.EmployeId == pj.EmployeId && p.DateHeure >= de && p.DateHeure <= a).OrderBy(p => p.DateHeure)
            .Select(p => new { p.Id, p.DateHeure, p.Sens, p.Source, p.Verification, p.Ignore, p.Motif, Pointeuse = db.Pointeuses.Where(x => x.Id == p.PointeuseId).Select(x => x.Libelle).FirstOrDefault() })
            .ToListAsync();
    }

    [HttpPut("{id:int}")]
    public async Task<PresenceJour> Corriger(int id, CorrectionPresence c) => await presence.Corriger(id, c, Login);

    [HttpPost("{id:int}/recalculer")]
    public async Task<object?> Recalculer(int id) => await presence.Recalculer(id);

    [HttpPost("valider"), Droit(ActionDroit.Modifier)]
    public async Task<object> Valider(ValidationJour v) => new { n = await presence.Valider(v.Date, v.ServiceId, v.Ids, true, v.Forcer, Login) };

    [HttpPost("devalider"), Droit(ActionDroit.Modifier)]
    public async Task<object> Devalider(ValidationJour v) => new { n = await presence.Valider(v.Date, v.ServiceId, v.Ids, false, true, Login) };

    [HttpGet("mois")]
    public async Task<object> Mois(int annee, int mois, int? serviceId, int? employeId)
    {
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        if (du <= auj) { try { await presence.Calculer(du, au < auj ? au : auj, employeId is int e ? [e] : null, serviceId); } catch (ErreurMetier) { } }
        var clotures = await db.CloturesPresence.AsNoTracking().Where(c => c.Annee == annee && c.Mois == mois).ToListAsync();
        return new { Lignes = await presence.Rapport(annee, mois, serviceId, employeId), Clotures = clotures };
    }

    [HttpPost("cloturer"), Droit(ActionDroit.Modifier)]
    public async Task<ClotureMoisPresence> Cloturer(ClotureMoisSaisie s) => await presence.Cloturer(s.Annee, s.Mois, s.ServiceId, s.Forcer, s.Commentaire, Login);

    [HttpDelete("clotures/{id:int}")]
    public async Task<IActionResult> Rouvrir(int id) { await presence.Rouvrir(id); return NoContent(); }

    [HttpGet("clotures")]
    public async Task<object> Clotures() => await db.CloturesPresence.AsNoTracking().OrderByDescending(c => c.Annee).ThenByDescending(c => c.Mois).Take(60).ToListAsync();
}

/// <summary>Congés et absences : demandes, décisions, soldes, ajustements.</summary>
[ApiController]
[Route("api/rh/absences")]
[Module(Modules.RhConges)]
public class AbsencesController(ErpDbContext db, RhService rh) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpGet]
    public async Task<object> Liste(StatutDemandeAbsence? statut, int? employeId, int? serviceId, DateOnly? du, DateOnly? au, int? typeId)
    {
        var q = db.DemandesAbsence.AsNoTracking().Include(d => d.Employe).Include(d => d.TypeAbsence).AsQueryable();
        if (statut != null) q = q.Where(d => d.Statut == statut);
        if (employeId != null) q = q.Where(d => d.EmployeId == employeId);
        if (serviceId != null) q = q.Where(d => d.Employe!.ServiceId == serviceId);
        if (typeId != null) q = q.Where(d => d.TypeAbsenceId == typeId);
        if (du != null) q = q.Where(d => d.Au >= du);
        if (au != null) q = q.Where(d => d.Du <= au);
        return await q.OrderByDescending(d => d.Du).Take(1000).Select(d => new
        {
            d.Id, d.Numero, d.EmployeId, Employe = d.Employe!.Prenom + " " + d.Employe.Nom, d.Employe.Matricule, d.TypeAbsenceId, Type = d.TypeAbsence!.Libelle,
            TypeCode = d.TypeAbsence.Code, d.TypeAbsence.Couleur, d.TypeAbsence.DecompteConges, d.Du, d.Au, d.DebutApresMidi, d.FinMatin, d.Heures, d.NbJours, d.Statut,
            d.Motif, d.Reponse, d.DemandePar, d.TraitePar, d.TraiteLe, d.CreeLe,
        }).ToListAsync();
    }

    [HttpGet("jours")]
    public async Task<object> Jours(DateOnly du, DateOnly au, bool apresMidi = false, bool finMatin = false) =>
        new { jours = await rh.JoursOuvrables(du, au, apresMidi, finMatin) };

    [HttpPost]
    public async Task<DemandeAbsence> Creer(DemandeAbsenceSaisie s) => await rh.EnregistrerDemande(null, s, Login);

    [HttpPut("{id:int}")]
    public async Task<DemandeAbsence> Modifier(int id, DemandeAbsenceSaisie s) => await rh.EnregistrerDemande(id, s, Login);

    [HttpPost("{id:int}/approuver")]
    public async Task<DemandeAbsence> Approuver(int id, DecisionAbsence d) => await rh.Decider(id, StatutDemandeAbsence.Approuvee, d.Reponse, d.Forcer, Login);

    [HttpPost("{id:int}/refuser")]
    public async Task<DemandeAbsence> Refuser(int id, DecisionAbsence d) => await rh.Decider(id, StatutDemandeAbsence.Refusee, d.Reponse, false, Login);

    [HttpPost("{id:int}/annuler")]
    public async Task<DemandeAbsence> Annuler(int id, DecisionAbsence d) => await rh.Decider(id, StatutDemandeAbsence.Annulee, d.Reponse, false, Login);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var d = await db.DemandesAbsence.FindAsync(id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut is StatutDemandeAbsence.Approuvee) throw new ErreurMetier("Demande approuvée : annulez-la (elle reste tracée).");
        db.PiecesJointes.RemoveRange(await db.PiecesJointes.Where(p => p.Entite == "DemandeAbsence" && p.EntiteId == id).ToListAsync());
        db.DemandesAbsence.Remove(d);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("soldes")]
    public async Task<object> Soldes(DateOnly? au, int? serviceId)
    {
        var s = await rh.Soldes(au);
        var emp = await db.Employes.AsNoTracking().Include(e => e.Service).Where(e => serviceId == null || e.ServiceId == serviceId)
            .Select(e => new { e.Id, e.Matricule, Nom = e.Prenom + " " + e.Nom, Service = e.Service != null ? e.Service.Libelle : null }).ToDictionaryAsync(e => e.Id);
        return s.Where(x => emp.ContainsKey(x.EmployeId)).Select(x => new { x.EmployeId, emp[x.EmployeId].Matricule, emp[x.EmployeId].Nom, emp[x.EmployeId].Service,
            x.Initial, x.Depuis, x.Acquis, x.Pris, x.Ajustements, x.EnAttente, x.Solde }).OrderBy(x => x.Nom);
    }

    [HttpGet("ajustements")]
    public async Task<object> Ajustements(int? employeId) => await db.AjustementsConges.AsNoTracking().Where(a => employeId == null || a.EmployeId == employeId)
        .OrderByDescending(a => a.Date).Take(500).Select(a => new { a.Id, a.EmployeId, Employe = db.Employes.Where(e => e.Id == a.EmployeId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefault(),
            a.Date, a.Jours, a.Motif, a.Utilisateur }).ToListAsync();

    [HttpPost("ajustements")]
    public async Task<AjustementConges> Ajuster(AjustementSaisie s)
    {
        if (s.Jours == 0) throw new ErreurMetier("Nombre de jours nul.");
        if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Motif obligatoire.");
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        var a = new AjustementConges { EmployeId = s.EmployeId, Date = s.Date, Jours = s.Jours, Motif = s.Motif.Trim(), Utilisateur = Login };
        db.AjustementsConges.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpDelete("ajustements/{id:int}")]
    public async Task<IActionResult> SupprimerAjustement(int id)
    {
        db.AjustementsConges.Remove(await db.AjustementsConges.FindAsync(id) ?? throw new ErreurMetier("Ajustement introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }
}

/// <summary>
/// Protocole ADMS (« push » HTTP) des pointeuses ZKTeco et compatibles (Anviz, Realand, Timmy… en mode iclock) :
/// à configurer sur l'appareil, menu Communication › Cloud Server / ADMS : adresse du serveur ERP et port.
/// Accès anonyme : la pointeuse est reconnue par son numéro de série enregistré et actif.
/// </summary>
[AllowAnonymous]
[Route("iclock")]
public class IclockController(PointeuseService service) : ControllerBase
{
    static ContentResult Texte(string s) => new() { Content = s, ContentType = "text/plain", StatusCode = 200 };

    async Task<string> Corps()
    {
        using var r = new StreamReader(Request.Body, Encoding.UTF8);
        return await r.ReadToEndAsync();
    }

    [HttpGet("cdata"), HttpGet("cdata.aspx")]
    public async Task<IActionResult> Poignee([FromQuery] string? SN, [FromQuery] string? options, [FromQuery] string? INFO)
    {
        var pt = await service.ParNumeroSerie(SN);
        if (pt == null) return Texte("ERROR: pointeuse inconnue");
        await service.MettreAJourInfo(pt, INFO);
        return Texte(PointeuseService.OptionsAdms(SN!));
    }

    [HttpPost("cdata"), HttpPost("cdata.aspx")]
    public async Task<IActionResult> Donnees([FromQuery] string? SN, [FromQuery] string? table)
    {
        var pt = await service.ParNumeroSerie(SN);
        var corps = await Corps();
        if (pt == null) return Texte("ERROR: pointeuse inconnue");
        var n = table?.ToUpperInvariant() switch
        {
            "ATTLOG" => await service.RecevoirAttlog(pt, corps),
            "OPERLOG" => await service.RecevoirOperlog(pt, corps),
            _ => corps.Split('\n').Count(l => l.Trim().Length > 0),
        };
        return Texte($"OK: {n}");
    }

    [HttpGet("getrequest"), HttpGet("getrequest.aspx")]
    public async Task<IActionResult> Commandes([FromQuery] string? SN, [FromQuery] string? INFO)
    {
        var pt = await service.ParNumeroSerie(SN);
        if (pt == null) return Texte("OK");
        await service.MettreAJourInfo(pt, INFO);
        return Texte(await service.CommandesEnAttente(pt));
    }

    [HttpPost("devicecmd"), HttpPost("devicecmd.aspx")]
    public async Task<IActionResult> Retours([FromQuery] string? SN)
    {
        var pt = await service.ParNumeroSerie(SN);
        var corps = await Corps();
        if (pt != null) await service.AccuserCommandes(pt, corps);
        return Texte("OK");
    }

    [HttpGet("ping"), HttpGet("ping.aspx")]
    public IActionResult Ping() => Texte("OK");
}

public record PointageApi(string Code, DateTime DateHeure, SensPointage? Sens, string? Verification);
public record EnvoiApi(List<PointageApi> Pointages);

/// <summary>
/// API générique de pointage (toute marque, logiciel tiers, application mobile, borne) : jeton de la pointeuse dans l'en-tête
/// « X-Pointeuse-Jeton » (ou « Authorization: Bearer … »).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/pointeuse-api")]
public class PointeuseApiController(ErpDbContext db, PointeuseService service) : ControllerBase
{
    async Task<Pointeuse> Authentifier()
    {
        var jeton = Request.Headers["X-Pointeuse-Jeton"].FirstOrDefault();
        var auth = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrEmpty(jeton) && auth?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true) jeton = auth[7..].Trim();
        if (string.IsNullOrWhiteSpace(jeton) || jeton.Length < 20) throw new ErreurMetier("Jeton de pointeuse manquant.");
        var pt = await db.Pointeuses.FirstOrDefaultAsync(p => p.Jeton == jeton && p.Actif && p.Type == TypePointeuse.ApiGenerique)
                 ?? throw new ErreurMetier("Jeton de pointeuse invalide ou pointeuse inactive.");
        if (!await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive)) throw new ErreurMetier("Module RH désactivé.");
        pt.DernierContact = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return pt;
    }

    [HttpPost("pointages")]
    public async Task<ResultatCollecte> Envoyer(EnvoiApi e)
    {
        var pt = await Authentifier();
        if (e.Pointages == null || e.Pointages.Count == 0) throw new ErreurMetier("Aucun pointage.");
        if (e.Pointages.Count > 5000) throw new ErreurMetier("5000 pointages au plus par envoi.");
        return await service.Recevoir(pt, e.Pointages.Where(p => !string.IsNullOrWhiteSpace(p.Code))
            .Select(p => new PointageRecu(p.Code, p.DateHeure.Kind == DateTimeKind.Utc ? p.DateHeure.ToLocalTime() : p.DateHeure, p.Sens ?? SensPointage.Auto, p.Verification)).ToList(),
            SourcePointage.Api);
    }

    [HttpGet("employes")]
    public async Task<object> Employes()
    {
        var pt = await Authentifier();
        return (await service.EmployesAPousser(pt)).Select(x => new { Code = x.CodePointeuse, x.Matricule, Nom = x.NomComplet, Carte = x.CarteRfid });
    }
}
