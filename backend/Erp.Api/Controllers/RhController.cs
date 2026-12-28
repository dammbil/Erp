using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record SortieEmploye(DateOnly Date, string Motif);
public record AjustementSaisie(int EmployeId, DateOnly Date, decimal Jours, string Motif);

/// <summary>Ressources humaines : fiche employeur, employés et ayants droit, contrats, alertes, tableau de bord.</summary>
[ApiController]
[Route("api/rh")]
[Module(Modules.Rh)]
public class RhController(ErpDbContext db, RhService rh, PresenceService presence, PaieService paie, Droits droits, DocumentsRh documents) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";
    static DateOnly Auj => DateOnly.FromDateTime(DateTime.Today);

    // ------------------------------------------------------------------ Tableau de bord
    [HttpGet("tableau-de-bord")]
    public async Task<object> TableauDeBord(int? serviceId)
    {
        await rh.VerifierActif();
        var emp = db.Employes.AsNoTracking().Where(e => e.Statut != StatutEmploye.Sorti);
        if (serviceId != null) emp = emp.Where(e => e.ServiceId == serviceId);
        var effectif = await emp.Select(e => new { e.Id, e.Sexe, e.ServiceId, e.DateNaissance, e.DateEmbauche, e.Statut }).ToListAsync();
        var ids = effectif.Select(e => e.Id).ToList();
        try { await presence.Calculer(Auj, Auj, ids); } catch (ErreurMetier) { }
        var jour = await db.PresencesJour.AsNoTracking().Where(p => p.Date == Auj && ids.Contains(p.EmployeId)).ToListAsync();
        var contrats = await db.ContratsTravail.AsNoTracking().Where(c => c.Statut == StatutContrat.Actif && ids.Contains(c.EmployeId)).Select(c => c.Type).ToListAsync();
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var debMois = new DateOnly(Auj.Year, Auj.Month, 1);
        var mois = await db.PresencesJour.AsNoTracking().Where(p => p.Date >= debMois && p.Date <= Auj && ids.Contains(p.EmployeId))
            .Select(p => new { p.Statut, p.RetardMin, p.HeuresSupMin, p.MinutesPrevues }).ToListAsync();
        var prevus = mois.Count(p => p.MinutesPrevues > 0);
        var demandes = await db.DemandesAbsence.CountAsync(d => d.Statut == StatutDemandeAbsence.Demandee);
        var nonReconnus = await db.Pointages.CountAsync(p => p.EmployeId == null && !p.Ignore);
        var alertes = await rh.Alertes();
        var pointeuses = await db.Pointeuses.AsNoTracking().Where(p => p.Actif).Select(p => new { p.Id, p.Libelle, p.Type, p.DernierContact, p.DernierMessage }).ToListAsync();
        double Age(DateOnly? d) => d == null ? 0 : (Auj.DayNumber - d.Value.DayNumber) / 365.25;
        var avecNaissance = effectif.Where(e => e.DateNaissance != null).ToList();
        return new
        {
            Effectif = effectif.Count,
            Hommes = effectif.Count(e => e.Sexe == Sexe.Homme), Femmes = effectif.Count(e => e.Sexe == Sexe.Femme),
            Suspendus = effectif.Count(e => e.Statut == StatutEmploye.Suspendu),
            AgeMoyen = avecNaissance.Count > 0 ? Math.Round(avecNaissance.Average(e => Age(e.DateNaissance)), 1) : 0,
            AncienneteMoyenne = effectif.Count > 0 ? Math.Round(effectif.Average(e => Age(e.DateEmbauche)), 1) : 0,
            Entrees = await db.Employes.CountAsync(e => e.DateEmbauche >= debMois),
            Sorties = await db.Employes.CountAsync(e => e.DateSortie >= debMois),
            Aujourdhui = new
            {
                Prevus = jour.Count(p => p.MinutesPrevues > 0),
                Presents = jour.Count(p => p.Statut is StatutPresence.Present or StatutPresence.Retard or StatutPresence.Incomplet or StatutPresence.NonPlanifie),
                Retards = jour.Count(p => p.Statut == StatutPresence.Retard),
                Absents = jour.Count(p => p.Statut == StatutPresence.Absent),
                Conges = jour.Count(p => p.Statut is StatutPresence.Conge or StatutPresence.Absence),
                Incomplets = jour.Count(p => p.Statut == StatutPresence.Incomplet),
            },
            Mois = new
            {
                TauxPresence = prevus > 0 ? Math.Round(100.0 * mois.Count(p => p.MinutesPrevues > 0 && p.Statut is StatutPresence.Present or StatutPresence.Retard or StatutPresence.Incomplet) / prevus, 1) : 0,
                TauxAbsenteisme = prevus > 0 ? Math.Round(100.0 * mois.Count(p => p.Statut is StatutPresence.Absent or StatutPresence.Absence) / prevus, 1) : 0,
                Retards = mois.Count(p => p.RetardMin > 0),
                MinutesRetard = mois.Sum(p => p.RetardMin),
                MinutesSup = mois.Sum(p => p.HeuresSupMin),
            },
            ParService = effectif.GroupBy(e => e.ServiceId).Select(g => new { Service = g.Key is int s ? services.GetValueOrDefault(s, "?") : "Sans service", Nb = g.Count() }).OrderByDescending(x => x.Nb),
            ParContrat = contrats.GroupBy(c => c).Select(g => new { Type = g.Key, Nb = g.Count() }).OrderByDescending(x => x.Nb),
            DemandesEnAttente = demandes,
            PointagesNonReconnus = nonReconnus,
            Alertes = alertes,
            Pointeuses = pointeuses,
        };
    }

    // ------------------------------------------------------------------ Fiche employeur
    [HttpGet("parametres"), LectureLibre]
    public async Task<object> Parametres()
    {
        var p = await db.ParametresRh.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresRh();
        var s = await db.Societes.AsNoTracking().FirstOrDefaultAsync();
        return new { Parametres = p, Societe = s };
    }

    [HttpPut("parametres")]
    public async Task<ParametresRh> EnregistrerParametres(ParametresRh s)
    {
        if (s.HeuresJour <= 0 || s.HeuresHebdomadaires <= 0) throw new ErreurMetier("Durées de travail invalides.");
        if (s.ToleranceRetardMin < 0 || s.ToleranceDepartMin < 0 || s.SeuilHeuresSupMin < 0 || s.AntiDoublonMin < 0 || s.CongesParMois < 0)
            throw new ErreurMetier("Valeurs négatives interdites.");
        var p = await db.ParametresRh.FirstOrDefaultAsync();
        if (p == null) { s.Id = 0; db.ParametresRh.Add(s); p = s; }
        else { s.Id = p.Id; db.Entry(p).CurrentValues.SetValues(s); }
        await db.SaveChangesAsync();
        return p;
    }

    // ------------------------------------------------------------------ Employés
    [HttpGet("employes"), LectureLibre]
    public async Task<object> Employes(string? q, int? serviceId, int? fonctionId, StatutEmploye? statut, bool tous = false,
        string? matricule = null, TypeContrat? typeContrat = null, DateOnly? embaucheDu = null, DateOnly? embaucheAu = null,
        DateOnly? finContratDu = null, DateOnly? finContratAu = null, Sexe? sexe = null, bool? sansContrat = null)
    {
        // Lecture libre (choix d'un employé dans les autres modules) : sans le droit de lecture RH, liste réduite à l'identité
        // professionnelle (ni CIN, ni téléphone, ni e-mail, ni naissance, ni contrat), et filtres sur ces données ignorés
        if (!await droits.Peut(Modules.Rh, ActionDroit.Lire))
        {
            var reduite = db.Employes.AsNoTracking().Where(e => statut != null ? e.Statut == statut : tous || e.Statut != StatutEmploye.Sorti);
            if (serviceId != null) reduite = reduite.Where(e => e.ServiceId == serviceId);
            if (fonctionId != null) reduite = reduite.Where(e => e.FonctionId == fonctionId);
            var cherche = (q ?? matricule)?.Trim().ToLower();
            if (!string.IsNullOrEmpty(cherche))
                reduite = reduite.Where(e => e.Nom.ToLower().Contains(cherche) || e.Prenom.ToLower().Contains(cherche) || e.Matricule.ToLower().Contains(cherche));
            return await reduite.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).Select(e => new
            {
                e.Id, e.Matricule, e.Civilite, e.Nom, e.Prenom, e.Statut, e.ServiceId, Service = e.Service != null ? e.Service.Libelle : null,
                e.FonctionId, Fonction = e.Fonction != null ? e.Fonction.Libelle : null, e.CodePointeuse, e.PlanningTypeId, e.DispenseePointage,
            }).ToListAsync();
        }
        var r = db.Employes.AsNoTracking().Include(e => e.Service).Include(e => e.Fonction).AsQueryable();
        if (statut != null) r = r.Where(e => e.Statut == statut);
        else if (!tous) r = r.Where(e => e.Statut != StatutEmploye.Sorti);
        if (serviceId != null) r = r.Where(e => e.ServiceId == serviceId);
        if (fonctionId != null) r = r.Where(e => e.FonctionId == fonctionId);
        if (!string.IsNullOrWhiteSpace(matricule)) { var m = matricule.Trim().ToLower(); r = r.Where(e => e.Matricule.ToLower().Contains(m)); }
        if (sexe != null) r = r.Where(e => e.Sexe == sexe);
        if (embaucheDu != null) r = r.Where(e => e.DateEmbauche >= embaucheDu);
        if (embaucheAu != null) r = r.Where(e => e.DateEmbauche <= embaucheAu);
        // Contrat actif : type, fin entre deux dates (renouvellements à prévoir), ou employés sans contrat actif
        var actifs = db.ContratsTravail.Where(c => c.Statut == StatutContrat.Actif);
        if (typeContrat != null) r = r.Where(e => actifs.Any(c => c.EmployeId == e.Id && c.Type == typeContrat));
        if (finContratDu != null) r = r.Where(e => actifs.Any(c => c.EmployeId == e.Id && c.DateFin >= finContratDu));
        if (finContratAu != null) r = r.Where(e => actifs.Any(c => c.EmployeId == e.Id && c.DateFin <= finContratAu));
        if (sansContrat == true) r = r.Where(e => !actifs.Any(c => c.EmployeId == e.Id));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            r = r.Where(e => e.Nom.ToLower().Contains(t) || e.Prenom.ToLower().Contains(t) || e.Matricule.ToLower().Contains(t) ||
                             (e.Cin != null && e.Cin.Contains(t)) || (e.CodePointeuse != null && e.CodePointeuse.ToLower() == t) || (e.Telephone != null && e.Telephone.Contains(t)));
        }
        var liste = await r.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).Select(e => new
        {
            e.Id, e.Matricule, e.Civilite, e.Nom, e.Prenom, e.Sexe, e.Cin, e.Telephone, e.Email, e.DateEmbauche, e.DateSortie, e.Statut,
            e.ServiceId, Service = e.Service != null ? e.Service.Libelle : null, e.FonctionId, Fonction = e.Fonction != null ? e.Fonction.Libelle : null,
            e.Categorie, e.CodePointeuse, e.PlanningTypeId, e.DispenseePointage, e.DateNaissance,
            Contrat = db.ContratsTravail.Where(c => c.EmployeId == e.Id && c.Statut == StatutContrat.Actif).OrderByDescending(c => c.DateDebut)
                .Select(c => new { c.Id, c.Numero, c.Type, c.DateFin }).FirstOrDefault(),
        }).ToListAsync();
        return liste;
    }

    [HttpGet("employes/nouveau-matricule")]
    public async Task<object> NouveauMatricule() => new { matricule = await rh.MatriculeSuivant() };

    [HttpGet("employes/{id:int}")]
    public async Task<object> Employe(int id)
    {
        var e = await db.Employes.AsNoTracking().Include(x => x.Service).Include(x => x.Fonction).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new ErreurMetier("Employé introuvable.");
        var ayants = await db.AyantsDroit.AsNoTracking().Where(a => a.EmployeId == id).OrderBy(a => a.DateNaissance).ToListAsync();
        var contrats = await db.ContratsTravail.AsNoTracking().Where(c => c.EmployeId == id).OrderByDescending(c => c.DateDebut).ToListAsync();
        var solde = (await rh.Soldes(null, [id])).FirstOrDefault();
        var responsable = e.ResponsableId is int r ? await db.Employes.AsNoTracking().Where(x => x.Id == r).Select(x => x.Prenom + " " + x.Nom).FirstOrDefaultAsync() : null;
        return new { Employe = e, Ayants = ayants, Contrats = contrats, Solde = solde, Responsable = responsable };
    }

    async Task Verifier(Employe s, int id)
    {
        if (string.IsNullOrWhiteSpace(s.Nom) || string.IsNullOrWhiteSpace(s.Prenom)) throw new ErreurMetier("Nom et prénom obligatoires.");
        s.Nom = s.Nom.Trim(); s.Prenom = s.Prenom.Trim();
        s.CodePointeuse = string.IsNullOrWhiteSpace(s.CodePointeuse) ? null : s.CodePointeuse.Trim();
        s.CarteRfid = string.IsNullOrWhiteSpace(s.CarteRfid) ? null : s.CarteRfid.Trim();
        s.Cin = string.IsNullOrWhiteSpace(s.Cin) ? null : s.Cin.Trim();
        if (s.Cin != null && s.Nationalite.StartsWith("Tunisien", StringComparison.OrdinalIgnoreCase) && (s.Cin.Length != 8 || !s.Cin.All(char.IsDigit)))
            throw new ErreurMetier("Le numéro de CIN tunisienne comporte 8 chiffres.");
        if (await db.Employes.AnyAsync(x => x.Matricule == s.Matricule && x.Id != id)) throw new ErreurMetier($"Le matricule {s.Matricule} existe déjà.");
        if (s.Cin != null && await db.Employes.AnyAsync(x => x.Cin == s.Cin && x.Id != id)) throw new ErreurMetier($"Un employé a déjà la CIN {s.Cin}.");
        if (s.CodePointeuse != null && await db.Employes.AnyAsync(x => x.CodePointeuse == s.CodePointeuse && x.Id != id))
            throw new ErreurMetier($"Le code pointeuse {s.CodePointeuse} est déjà attribué.");
        if (s.CarteRfid != null && await db.Employes.AnyAsync(x => x.CarteRfid == s.CarteRfid && x.Id != id)) throw new ErreurMetier("Ce badge / carte est déjà attribué.");
        if (s.ResponsableId == id && id != 0) throw new ErreurMetier("Un employé ne peut pas être son propre responsable.");
        if (s.DateSortie != null && s.DateSortie < s.DateEmbauche) throw new ErreurMetier("La date de sortie précède l'embauche.");
        if (s.DateNaissance != null && s.DateNaissance > Auj.AddYears(-15)) throw new ErreurMetier("Date de naissance invalide (moins de 15 ans).");
        if (s.SalaireBase < 0 || s.TauxHoraire < 0 || s.EnfantsACharge < 0) throw new ErreurMetier("Valeurs négatives interdites.");
        if (s.PhotoBase64?.Length > 2_000_000) throw new ErreurMetier("Photo trop volumineuse (1,5 Mo maximum).");
        s.Service = null; s.Fonction = null;
    }

    [HttpPost("employes")]
    public async Task<Employe> CreerEmploye(Employe s)
    {
        await rh.VerifierActif();
        s.Id = 0; s.CreeLe = DateTime.UtcNow;
        s.UtilisateurId = null; // compte d'accès : seulement par « Accès à l'espace employé » (contrôles des comptes protégés)
        if (string.IsNullOrWhiteSpace(s.Matricule)) s.Matricule = await rh.MatriculeSuivant();
        s.Matricule = s.Matricule.Trim();
        await Verifier(s, 0);
        db.Employes.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    [HttpPut("employes/{id:int}")]
    public async Task<Employe> ModifierEmploye(int id, Employe s)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        s.Id = id; s.CreeLe = e.CreeLe;
        s.UtilisateurId = e.UtilisateurId; // jamais depuis la fiche : un compte se relie par « Accès à l'espace employé »
        if (string.IsNullOrWhiteSpace(s.Matricule)) s.Matricule = e.Matricule;
        s.Matricule = s.Matricule.Trim();
        await Verifier(s, id);
        // Le salaire change par « Changer le salaire » (historique daté) ; une simple correction reste possible tant qu'il n'y a ni historique ni bulletin validé
        if (s.SalaireBase != e.SalaireBase || s.TauxHoraire != e.TauxHoraire || (s.TypeSalaire ?? "Mensuel") != (e.TypeSalaire ?? "Mensuel"))
        {
            if (await db.HistoriquesSalaire.AnyAsync(h => h.EmployeId == id) || await db.BulletinsPaie.AnyAsync(b => b.EmployeId == id && b.Statut == StatutBulletin.Valide))
                throw new ErreurMetier("Le salaire se modifie avec « Changer le salaire » (date d'effet et historique), pas depuis la fiche.");
        }
        var planningChange = e.PlanningTypeId != s.PlanningTypeId || e.DispenseePointage != s.DispenseePointage || e.ServiceId != s.ServiceId;
        db.Entry(e).CurrentValues.SetValues(s);
        await db.SaveChangesAsync();
        if (planningChange) { try { await presence.Calculer(Auj.AddDays(-7) < e.DateEmbauche ? e.DateEmbauche : Auj.AddDays(-7), Auj, [id]); } catch (ErreurMetier) { } }
        return e;
    }

    [HttpPost("employes/{id:int}/sortie")]
    public async Task<Employe> Sortie(int id, SortieEmploye s)
    {
        if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Motif de sortie obligatoire.");
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        if (s.Date < e.DateEmbauche) throw new ErreurMetier("La date de sortie précède l'embauche.");
        e.Statut = StatutEmploye.Sorti; e.DateSortie = s.Date; e.MotifSortie = s.Motif.Trim();
        foreach (var c in await db.ContratsTravail.Where(c => c.EmployeId == id && c.Statut == StatutContrat.Actif).ToListAsync())
        {
            c.Statut = c.DateFin != null && c.DateFin <= s.Date ? StatutContrat.Termine : StatutContrat.Resilie;
            if (c.Statut == StatutContrat.Resilie) { c.DateRupture = s.Date; c.MotifRupture = s.Motif.Trim(); }
        }
        // Les journées de présence après la sortie (non validées) sont retirées
        var apres = await db.PresencesJour.Where(p => p.EmployeId == id && p.Date > s.Date && !p.Valide).ToListAsync();
        db.PresencesJour.RemoveRange(apres);
        await db.SaveChangesAsync();
        return e;
    }

    [HttpPost("employes/{id:int}/statut")]
    public async Task<Employe> ChangerStatut(int id, [FromQuery] StatutEmploye statut)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        if (statut == StatutEmploye.Sorti) throw new ErreurMetier("Utilisez « Sortie » pour enregistrer la date et le motif.");
        e.Statut = statut;
        if (statut == StatutEmploye.Actif) { e.DateSortie = null; e.MotifSortie = null; }
        await db.SaveChangesAsync();
        return e;
    }

    [HttpDelete("employes/{id:int}")]
    public async Task<IActionResult> SupprimerEmploye(int id)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        if (await db.Pointages.AnyAsync(p => p.EmployeId == id) || await db.PresencesJour.AnyAsync(p => p.EmployeId == id && p.Valide)
            || await db.ContratsTravail.AnyAsync(c => c.EmployeId == id && c.Statut != StatutContrat.Brouillon))
            throw new ErreurMetier("L'employé a des pointages, une présence validée ou des contrats : enregistrez plutôt sa sortie (l'historique est conservé).");
        if (await db.Employes.AnyAsync(x => x.ResponsableId == id) || await db.ServicesRh.AnyAsync(s => s.ResponsableId == id))
            throw new ErreurMetier("L'employé est responsable d'autres employés ou d'un service.");
        db.AyantsDroit.RemoveRange(await db.AyantsDroit.Where(a => a.EmployeId == id).ToListAsync());
        db.HistoriquesSalaire.RemoveRange(await db.HistoriquesSalaire.Where(a => a.EmployeId == id).ToListAsync());
        db.PresencesJour.RemoveRange(await db.PresencesJour.Where(a => a.EmployeId == id).ToListAsync());
        db.AffectationsPlanning.RemoveRange(await db.AffectationsPlanning.Where(a => a.EmployeId == id).ToListAsync());
        db.AjustementsConges.RemoveRange(await db.AjustementsConges.Where(a => a.EmployeId == id).ToListAsync());
        db.PiecesJointes.RemoveRange(await db.PiecesJointes.Where(p => p.Entite == "Employe" && p.EntiteId == id).ToListAsync());
        db.Employes.Remove(e);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Historique des salaires
    [HttpGet("employes/{id:int}/salaires")]
    public async Task<object> Salaires(int id)
    {
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        var h = await db.HistoriquesSalaire.AsNoTracking().Where(x => x.EmployeId == id).OrderByDescending(x => x.DateEffet).ToListAsync();
        if (h.Count == 0)
            return new[] { new { Id = 0, DateEffet = e.DateEmbauche, e.SalaireBase, e.TypeSalaire, e.TauxHoraire, Motif = (string?)"Salaire à l'embauche", Utilisateur = (string?)null,
                CreeLe = (DateTime?)null, ContratTravailId = (int?)null, Variation = (decimal?)null } };
        return h.Select((x, i) =>
        {
            var prec = i + 1 < h.Count ? h[i + 1] : null;
            decimal? variation = prec is { SalaireBase: > 0 } ? Math.Round((x.SalaireBase - prec.SalaireBase) / prec.SalaireBase * 100, 2) : null;
            return new { x.Id, x.DateEffet, x.SalaireBase, x.TypeSalaire, x.TauxHoraire, x.Motif, x.Utilisateur, CreeLe = (DateTime?)x.CreeLe, x.ContratTravailId, Variation = variation };
        }).ToList();
    }

    [HttpPost("employes/{id:int}/salaires"), Droit(ActionDroit.Modifier)]
    public async Task<object> ChangerSalaire(int id, ChangementSalaire c)
    {
        var h = await rh.ChangerSalaire(id, c, Login);
        var r = await paie.AppliquerChangementSalaire(id, c.DateEffet, c.Rappel, Login);
        return new { Historique = h, Paie = r };
    }

    [HttpPut("salaires/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<object> ModifierSalaire(int id, ChangementSalaire c)
    {
        var employeId = await db.HistoriquesSalaire.Where(x => x.Id == id).Select(x => (int?)x.EmployeId).FirstOrDefaultAsync() ?? throw new ErreurMetier("Ligne d'historique introuvable.");
        var depuis = await rh.ModifierSalaire(id, c, Login);
        return new { Paie = await paie.AppliquerChangementSalaire(employeId, depuis, c.Rappel, Login) };
    }

    [HttpDelete("salaires/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<object> SupprimerSalaire(int id)
    {
        var h = await db.HistoriquesSalaire.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ligne d'historique introuvable.");
        await rh.SupprimerSalaire(id);
        return new { Paie = await paie.AppliquerChangementSalaire(h.EmployeId, h.DateEffet, true, Login) };
    }

    // ------------------------------------------------------------------ Ayants droit
    [HttpPost("employes/{id:int}/ayants")]
    public async Task<AyantDroit> AjouterAyant(int id, AyantDroit a)
    {
        if (!await db.Employes.AnyAsync(e => e.Id == id)) throw new ErreurMetier("Employé introuvable.");
        if (string.IsNullOrWhiteSpace(a.Nom)) throw new ErreurMetier("Nom obligatoire.");
        a.Id = 0; a.EmployeId = id;
        db.AyantsDroit.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpPut("ayants/{id:int}")]
    public async Task<AyantDroit> ModifierAyant(int id, AyantDroit s)
    {
        var a = await db.AyantsDroit.FindAsync(id) ?? throw new ErreurMetier("Ayant droit introuvable.");
        if (string.IsNullOrWhiteSpace(s.Nom)) throw new ErreurMetier("Nom obligatoire.");
        s.Id = id; s.EmployeId = a.EmployeId;
        db.Entry(a).CurrentValues.SetValues(s);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpDelete("ayants/{id:int}")]
    public async Task<IActionResult> SupprimerAyant(int id)
    {
        db.AyantsDroit.Remove(await db.AyantsDroit.FindAsync(id) ?? throw new ErreurMetier("Ayant droit introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Contrats
    [HttpGet("contrats")]
    public async Task<object> Contrats(StatutContrat? statut, TypeContrat? type, int? employeId, string? q, bool echeance = false)
    {
        var r = db.ContratsTravail.AsNoTracking().Include(c => c.Employe).AsQueryable();
        if (statut != null) r = r.Where(c => c.Statut == statut);
        if (type != null) r = r.Where(c => c.Type == type);
        if (employeId != null) r = r.Where(c => c.EmployeId == employeId);
        if (echeance) { var lim = Auj.AddDays((await rh.Parametres()).AlerteContratJours); r = r.Where(c => c.Statut == StatutContrat.Actif && c.DateFin != null && c.DateFin <= lim); }
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); r = r.Where(c => c.Numero.ToLower().Contains(t) || c.Employe!.Nom.ToLower().Contains(t) || c.Employe.Prenom.ToLower().Contains(t) || c.Employe.Matricule.ToLower().Contains(t)); }
        return await r.OrderByDescending(c => c.DateDebut).ThenByDescending(c => c.Id).Take(1000).Select(c => new
        {
            c.Id, c.Numero, c.EmployeId, Employe = c.Employe!.Prenom + " " + c.Employe.Nom, c.Employe.Matricule, c.Type, c.Statut, c.Avenant, c.DateDebut, c.DateFin,
            c.FinPeriodeEssai, c.SalaireBase, c.HeuresHebdomadaires, c.DateRupture, c.ContratPrecedentId,
        }).ToListAsync();
    }

    [HttpGet("contrats/{id:int}")]
    public async Task<object> Contrat(int id)
    {
        var c = await db.ContratsTravail.AsNoTracking().Include(x => x.Employe).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        var prec = c.ContratPrecedentId is int p ? await db.ContratsTravail.AsNoTracking().Where(x => x.Id == p).Select(x => new { x.Id, x.Numero }).FirstOrDefaultAsync() : null;
        var suivants = await db.ContratsTravail.AsNoTracking().Where(x => x.ContratPrecedentId == id).Select(x => new { x.Id, x.Numero, x.Statut, x.Avenant }).ToListAsync();
        return new { Contrat = c, Precedent = prec, Suivants = suivants };
    }

    void VerifierContrat(ContratTravail s)
    {
        if (s.DateFin != null && s.DateFin < s.DateDebut) throw new ErreurMetier("La date de fin précède la date de début.");
        if (s.FinPeriodeEssai != null && s.FinPeriodeEssai < s.DateDebut) throw new ErreurMetier("La fin de période d'essai précède le début du contrat.");
        if (s.SalaireBase < 0 || s.HeuresHebdomadaires < 0 || s.PreavisJours < 0) throw new ErreurMetier("Valeurs négatives interdites.");
        s.Employe = null;
    }

    [HttpPost("contrats")]
    public async Task<ContratTravail> CreerContrat(ContratTravail s)
    {
        await rh.VerifierActif();
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.EmployeId) ?? throw new ErreurMetier("Employé introuvable.");
        if (s.DateDebut == default) s.DateDebut = e.DateEmbauche;
        VerifierContrat(s);
        s.Id = 0; s.Numero = await rh.NumeroContrat(); s.Statut = StatutContrat.Brouillon; s.Utilisateur = Login; s.CreeLe = DateTime.UtcNow;
        s.ServiceId ??= e.ServiceId; s.FonctionId ??= e.FonctionId;
        db.ContratsTravail.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    [HttpPut("contrats/{id:int}")]
    public async Task<ContratTravail> ModifierContrat(int id, ContratTravail s)
    {
        var c = await db.ContratsTravail.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        VerifierContrat(s);
        if (c.Statut == StatutContrat.Brouillon)
        {
            s.Id = id; s.Numero = c.Numero; s.Statut = c.Statut; s.EmployeId = c.EmployeId; s.Utilisateur = c.Utilisateur; s.CreeLe = c.CreeLe;
            s.ContratPrecedentId = c.ContratPrecedentId; s.DateRupture = c.DateRupture; s.MotifRupture = c.MotifRupture;
            db.Entry(c).CurrentValues.SetValues(s);
        }
        else
        {
            // Contrat en vigueur ou clos : seuls les éléments administratifs restent modifiables (le reste passe par un avenant)
            c.SigneLe = s.SigneLe; c.Notes = s.Notes; c.FinPeriodeEssai = s.FinPeriodeEssai; c.PreavisJours = s.PreavisJours;
            if (c.Statut == StatutContrat.Actif && s.DateFin != c.DateFin)
            {
                if (s.DateFin != null && s.DateFin < c.DateDebut) throw new ErreurMetier("La date de fin précède la date de début.");
                c.DateFin = s.DateFin;
            }
        }
        await db.SaveChangesAsync();
        return c;
    }

    [HttpPost("contrats/{id:int}/activer")]
    public async Task<ContratTravail> Activer(int id) => await rh.Activer(id);

    [HttpPost("contrats/{id:int}/renouveler")]
    public async Task<ContratTravail> Renouveler(int id, bool avenant = false) => await rh.Renouveler(id, avenant, Login);

    [HttpPost("contrats/{id:int}/rompre")]
    public async Task<ContratTravail> Rompre(int id, RuptureContrat r) => await rh.Rompre(id, r);

    [HttpPost("contrats/{id:int}/terminer")]
    public async Task<ContratTravail> Terminer(int id)
    {
        var c = await db.ContratsTravail.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContrat.Actif) throw new ErreurMetier("Seul un contrat actif peut être terminé.");
        if (c.DateFin == null) throw new ErreurMetier("Contrat sans date de fin : utilisez la rupture.");
        c.Statut = StatutContrat.Termine;
        await db.SaveChangesAsync();
        return c;
    }

    [HttpDelete("contrats/{id:int}")]
    public async Task<IActionResult> SupprimerContrat(int id)
    {
        var c = await db.ContratsTravail.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContrat.Brouillon) throw new ErreurMetier("Seul un contrat en brouillon peut être supprimé (les autres sont conservés pour l'historique).");
        db.PiecesJointes.RemoveRange(await db.PiecesJointes.Where(p => p.Entite == "ContratTravail" && p.EntiteId == id).ToListAsync());
        db.ContratsTravail.Remove(c);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("alertes")]
    public async Task<object> Alertes(int? jours) => await rh.Alertes(jours);

    /// <summary>
    /// Données d'une attestation ou d'un certificat de travail ; avec <paramref name="salaires"/>, les derniers bulletins validés
    /// pour l'attestation de salaire (droit de lecture sur la paie exigé).
    /// </summary>
    [HttpGet("employes/{id:int}/document")]
    public async Task<object> Document(int id, int? salaires = null)
    {
        object? lignes = null;
        if (salaires is > 0)
        {
            await droits.Exiger(Modules.RhPaie, ActionDroit.Lire);
            lignes = (await documents.DerniersBulletins(id, salaires.Value)).Select(b => new { b.Annee, b.Mois, b.Numero, b.SalaireBase, b.Brut, b.NetAPayer }).ToList();
        }
        var e = await db.Employes.AsNoTracking().Include(x => x.Service).Include(x => x.Fonction).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        var c = await db.ContratsTravail.AsNoTracking().Where(x => x.EmployeId == id && x.Statut != StatutContrat.Brouillon).OrderByDescending(x => x.DateDebut).FirstOrDefaultAsync();
        return new { Employe = e, Contrat = c, Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(), Parametres = await rh.Parametres(), Salaires = lignes };
    }
}

// ------------------------------------------------------------------ Référentiels RH
[Route("api/rh/services"), Module(Modules.Rh)] public class ServicesRhController(ErpDbContext db) : CrudController<ServiceRh>(db);
[Route("api/rh/fonctions"), Module(Modules.Rh)] public class FonctionsRhController(ErpDbContext db) : CrudController<FonctionRh>(db);
[Route("api/rh/types-absence"), Module(Modules.Rh)] public class TypesAbsenceController(ErpDbContext db) : CrudController<TypeAbsence>(db);
[Route("api/rh/feries"), Module(Modules.RhPresence)]
public class JoursFeriesController(ErpDbContext db) : CrudController<JourFerie>(db)
{
    public override async Task<List<JourFerie>> Liste() => await Db.JoursFeries.AsNoTracking().OrderBy(f => f.Date).ToListAsync();
}
