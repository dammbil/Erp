using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record StatutCessionDto(StatutCession Statut, DateOnly? Date);
public record RemboursementDto(DateOnly Date, decimal Montant, string? Mode, string? Note);
public record DecisionHeuresSup(List<int> Ids, bool Approuver, string? Commentaire);
public record MoisDto(int Annee, int Mois);
public record AnnulationDto(string? Motif);
public record NotificationDto(DateOnly? Date);

/// <summary>Mois dont le bulletin de l'employé est validé ou dont la paie est clôturée : plus rien n'y change.</summary>
static class Verrou
{
    public static async Task<bool> MoisFige(ErpDbContext db, int employeId, int annee, int mois) =>
        await db.PeriodesPaie.AnyAsync(p => p.Annee == annee && p.Mois == mois && p.Statut == StatutPeriodePaie.Cloturee)
        || await db.BulletinsPaie.AnyAsync(b => b.EmployeId == employeId && b.Annee == annee && b.Mois == mois && b.Statut == StatutBulletin.Valide);
}

// ====================================================================== Cessions et saisies sur salaire
[ApiController]
[Route("api/rh/paie/cessions")]
[Module(Modules.RhPaie)]
public class CessionsSalaireController(ErpDbContext db, PaieService paie) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpGet]
    public async Task<object> Liste(int? employeId, bool tous = false) => await db.CessionsSalaire.AsNoTracking().Include(x => x.Employe)
        .Where(x => (employeId == null || x.EmployeId == employeId) && (tous || x.Statut == StatutCession.Active || x.Statut == StatutCession.Suspendue))
        .OrderBy(x => x.Employe!.Nom).ThenBy(x => x.DateActe)
        .Select(x => new
        {
            x.Id, x.EmployeId, Employe = x.Employe!.Prenom + " " + x.Employe.Nom, x.Employe.Matricule, x.Type, x.Beneficiaire, x.BeneficiaireRib, x.BeneficiaireAdresse,
            x.Reference, x.Juridiction, x.DateActe, x.MontantTotal, x.Mensualite, x.Pourcentage, x.DebutRetenue, x.FinRetenue, x.Retenu,
            Reste = x.MontantTotal == null ? (decimal?)null : x.MontantTotal - x.Retenu, x.Statut, x.DateLevee, x.Notes, x.Utilisateur,
        }).ToListAsync();

    static void Controler(CessionSalaire s)
    {
        if (string.IsNullOrWhiteSpace(s.Beneficiaire)) throw new ErreurMetier("Indiquez le bénéficiaire (banque, créancier, ayant droit de la pension).");
        if (s.Pourcentage < 0 || s.Pourcentage > 100) throw new ErreurMetier("Pourcentage entre 0 et 100.");
        if (s.Pourcentage == 0 && s.Mensualite <= 0) throw new ErreurMetier("Indiquez la retenue mensuelle ou un pourcentage du net.");
        if (s.MontantTotal is <= 0) throw new ErreurMetier("Montant total positif (ou vide pour une retenue sans limite).");
        if (s.Type != TypeCession.PensionAlimentaire && s.MontantTotal == null && s.FinRetenue == null)
            throw new ErreurMetier("Indiquez le montant total à retenir ou le dernier mois de retenue.");
        if (s.DebutRetenue is < 200001 or > 210012 || s.DebutRetenue % 100 is < 1 or > 12) throw new ErreurMetier("Premier mois de retenue invalide.");
        if (s.FinRetenue != null && s.FinRetenue < s.DebutRetenue) throw new ErreurMetier("Le dernier mois précède le premier.");
    }

    [HttpPost]
    public async Task<CessionSalaire> Ajouter(CessionSalaire s)
    {
        await paie.VerifierActif();
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        if (s.DebutRetenue == 0) s.DebutRetenue = s.DateActe.Year * 100 + s.DateActe.Month;
        Controler(s);
        s.Id = 0; s.Employe = null; s.Retenu = 0; s.Statut = StatutCession.Active; s.DateLevee = null; s.Utilisateur = Login; s.CreeLe = DateTime.UtcNow;
        db.CessionsSalaire.Add(s);
        await db.SaveChangesAsync();
        await Recalculer(s);
        return s;
    }

    [HttpPut("{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<CessionSalaire> Modifier(int id, CessionSalaire s)
    {
        var c = await db.CessionsSalaire.FindAsync(id) ?? throw new ErreurMetier("Cession introuvable.");
        s.Type = c.Type == s.Type || c.Retenu == 0 ? s.Type : c.Type;
        Controler(s);
        if (s.MontantTotal != null && s.MontantTotal < c.Retenu) throw new ErreurMetier($"Le total ne peut pas être inférieur au déjà retenu ({c.Retenu:0.000}).");
        c.Type = s.Type; c.Beneficiaire = s.Beneficiaire; c.BeneficiaireRib = s.BeneficiaireRib; c.BeneficiaireAdresse = s.BeneficiaireAdresse; c.Reference = s.Reference;
        c.Juridiction = s.Juridiction; c.DateActe = s.DateActe; c.MontantTotal = s.MontantTotal; c.Mensualite = s.Mensualite; c.Pourcentage = s.Pourcentage;
        c.DebutRetenue = s.DebutRetenue; c.FinRetenue = s.FinRetenue; c.Notes = s.Notes;
        await db.SaveChangesAsync();
        await paie.MajPrets([c.EmployeId]);
        await Recalculer(c);
        return c;
    }

    /// <summary>Suspendre, reprendre ou lever (mainlevée) une cession.</summary>
    [HttpPost("{id:int}/statut"), Droit(ActionDroit.Modifier)]
    public async Task<CessionSalaire> Statut(int id, StatutCessionDto d)
    {
        var c = await db.CessionsSalaire.FindAsync(id) ?? throw new ErreurMetier("Cession introuvable.");
        if (d.Statut == StatutCession.Soldee) throw new ErreurMetier("Une cession se solde d'elle-même quand le total est retenu.");
        c.Statut = d.Statut;
        c.DateLevee = d.Statut == StatutCession.Levee ? d.Date ?? DateOnly.FromDateTime(DateTime.Today) : null;
        await db.SaveChangesAsync();
        await Recalculer(c);
        return c;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var c = await db.CessionsSalaire.FindAsync(id) ?? throw new ErreurMetier("Cession introuvable.");
        if (await db.LignesBulletin.AnyAsync(l => l.CessionSalaireId == id && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide)))
            throw new ErreurMetier("Des retenues ont déjà été versées : levez la cession plutôt que de la supprimer.");
        db.CessionsSalaire.Remove(c);
        await db.SaveChangesAsync();
        await Recalculer(c);
        return NoContent();
    }

    /// <summary>Retenues du mois par bénéficiaire, pour reverser les sommes (ordre de virement aux créanciers).</summary>
    [HttpGet("etat")]
    public async Task<object> Etat(int annee, int mois)
    {
        var lignes = await db.LignesBulletin.AsNoTracking().Where(l => l.CessionSalaireId != null)
            .Join(db.BulletinsPaie.Where(b => b.Annee == annee && b.Mois == mois), l => l.BulletinPaieId, b => b.Id, (l, b) => new { l, b })
            .Join(db.CessionsSalaire, x => x.l.CessionSalaireId, c => c.Id, (x, c) => new
            {
                CessionId = c.Id, x.b.Matricule, x.b.NomComplet, x.b.Cin, c.Type, c.Beneficiaire, c.BeneficiaireRib, c.Reference, c.Juridiction,
                Montant = x.l.Retenue, BulletinValide = x.b.Statut == StatutBulletin.Valide, c.MontantTotal, c.Retenu,
            }).OrderBy(x => x.Beneficiaire).ThenBy(x => x.NomComplet).ToListAsync();
        return new
        {
            Lignes = lignes,
            ParBeneficiaire = lignes.GroupBy(x => new { x.Beneficiaire, x.BeneficiaireRib })
                .Select(g => new { g.Key.Beneficiaire, g.Key.BeneficiaireRib, Nb = g.Count(), Montant = g.Sum(x => x.Montant) }).ToList(),
            Total = lignes.Sum(x => x.Montant),
        };
    }

    async Task Recalculer(CessionSalaire c)
    {
        var debut = new DateOnly(c.DebutRetenue / 100, c.DebutRetenue % 100, 1);
        await paie.RecalculerBrouillons(c.EmployeId, debut, DateOnly.FromDateTime(DateTime.Today).AddMonths(2), Login);
    }
}

// ====================================================================== Prêts et avances : échéancier, remboursements hors paie
[ApiController]
[Route("api/rh/paie/prets")]
[Module(Modules.RhPaie)]
public class PretsDetailController(ErpDbContext db, PaieService paie) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    /// <summary>Retenues déjà faites (bulletins), remboursements hors paie et échéances restantes prévues.</summary>
    [HttpGet("{id:int}/echeancier")]
    public async Task<object> Echeancier(int id)
    {
        var p = await db.PretsSalaries.AsNoTracking().Include(x => x.Employe).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Prêt introuvable.");
        var retenues = await db.LignesBulletin.AsNoTracking().Where(l => l.PretSalarieId == id)
            .Join(db.BulletinsPaie, l => l.BulletinPaieId, b => b.Id, (l, b) => new { b.Annee, b.Mois, l.Retenue, Valide = b.Statut == StatutBulletin.Valide, BulletinId = b.Id })
            .OrderBy(x => x.Annee).ThenBy(x => x.Mois).ToListAsync();
        var manuels = await db.RemboursementsPret.AsNoTracking().Where(r => r.PretSalarieId == id).OrderBy(r => r.Date).ToListAsync();
        var faits = retenues.Where(x => x.Valide).Sum(x => x.Retenue) + manuels.Sum(x => x.Montant);
        var reste = Math.Max(0, p.Montant - faits);
        // Échéances futures : à partir du mois après le dernier bulletin validé (ou du début de retenue)
        var dernier = retenues.Where(x => x.Valide).Select(x => x.Annee * 100 + x.Mois).DefaultIfEmpty(0).Max();
        var depuis = Math.Max(p.DebutRetenue, dernier == 0 ? 0 : (dernier % 100 == 12 ? (dernier / 100 + 1) * 100 + 1 : dernier + 1));
        var prevues = RetenuesSalaire.Echeancier(reste, p.Mensualite, depuis, p.EstReporte).Select(x => new { Mois = x.Mois, x.Montant }).ToList();
        return new
        {
            Pret = new { p.Id, p.Type, p.Date, p.Montant, p.Mensualite, p.DebutRetenue, p.MoisReportes, p.Motif, p.Solde, Employe = p.Employe!.NomComplet, p.Employe.Matricule },
            Retenues = retenues, Remboursements = manuels, Rembourse = faits, Reste = reste, Prevues = prevues,
            FinPrevue = prevues.Count > 0 ? prevues[^1].Mois : (int?)null,
        };
    }

    /// <summary>Remboursement hors paie (anticipé, en espèces, déduit du solde de tout compte…).</summary>
    [HttpPost("{id:int}/remboursements"), Droit(ActionDroit.Modifier)]
    public async Task<RemboursementPret> Rembourser(int id, RemboursementDto d)
    {
        var p = await db.PretsSalaries.FindAsync(id) ?? throw new ErreurMetier("Prêt introuvable.");
        if (d.Montant <= 0) throw new ErreurMetier("Montant positif.");
        if (d.Montant > p.Montant - p.Rembourse + 0.0005m) throw new ErreurMetier($"Le montant dépasse le reste dû ({p.Montant - p.Rembourse:0.000}).");
        var r = new RemboursementPret { PretSalarieId = id, Date = d.Date, Montant = Montant.A3(d.Montant), Mode = d.Mode, Note = d.Note, Utilisateur = Login };
        db.RemboursementsPret.Add(r);
        await db.SaveChangesAsync();
        await paie.MajPrets([p.EmployeId]);
        await paie.RecalculerBrouillons(p.EmployeId, d.Date, DateOnly.FromDateTime(DateTime.Today).AddMonths(2), Login);
        return r;
    }

    [HttpDelete("remboursements/{rid:int}"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> SupprimerRemboursement(int rid)
    {
        var r = await db.RemboursementsPret.FindAsync(rid) ?? throw new ErreurMetier("Remboursement introuvable.");
        var p = await db.PretsSalaries.FindAsync(r.PretSalarieId);
        db.RemboursementsPret.Remove(r);
        await db.SaveChangesAsync();
        if (p != null)
        {
            await paie.MajPrets([p.EmployeId]);
            await paie.RecalculerBrouillons(p.EmployeId, r.Date, DateOnly.FromDateTime(DateTime.Today).AddMonths(2), Login);
        }
        return NoContent();
    }
}

// ====================================================================== Heures supplémentaires
[ApiController]
[Route("api/rh/heures-sup")]
[Module(Modules.RhPresence)]
public class HeuresSupController(ErpDbContext db, PaieService paie, PresenceService presence) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpGet]
    public async Task<object> Liste(int annee, int mois, int? employeId, StatutHeuresSup? statut)
    {
        var du = new DateOnly(annee, mois, 1); var au = du.AddMonths(1).AddDays(-1);
        var p = await paie.Parametres();
        var l = await db.HeuresSupSaisies.AsNoTracking().Include(x => x.Employe)
            .Where(x => x.Date >= du && x.Date <= au && (employeId == null || x.EmployeId == employeId) && (statut == null || x.Statut == statut))
            .OrderBy(x => x.Date).ThenBy(x => x.Employe!.Nom).ToListAsync();
        var figes = new HashSet<int>();
        foreach (var id in l.Select(x => x.EmployeId).Distinct())
            if (await Verrou.MoisFige(db, id, annee, mois)) figes.Add(id);
        return new
        {
            Valider = p.ValiderHeuresSup,
            Lignes = l.Select(x => new
            {
                x.Id, x.EmployeId, Employe = x.Employe!.NomComplet, x.Employe.Matricule, x.Date, x.Heures, x.Categorie,
                Majoration = RetenuesSalaire.Majoration(p, x.Categorie, 48, x.Majoration), MajorationPropre = x.Majoration,
                x.Motif, x.Statut, x.Source, x.DecidePar, x.DecideLe, x.CommentaireDecision, x.CreePar, Fige = figes.Contains(x.EmployeId),
            }),
            Totaux = l.GroupBy(x => x.Statut).Select(g => new { Statut = g.Key, Heures = g.Sum(x => x.Heures) }),
        };
    }

    async Task Ouvert(int employeId, DateOnly d)
    {
        if (await Verrou.MoisFige(db, employeId, d.Year, d.Month)) throw new ErreurMetier($"La paie de {d.Month:00}/{d.Year} de cet employé est validée ou clôturée.");
    }

    [HttpPost]
    public async Task<HeuresSupSaisie> Ajouter(HeuresSupSaisie s)
    {
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        if (s.Heures <= 0 || s.Heures > 24) throw new ErreurMetier("Nombre d'heures entre 0 et 24.");
        await Ouvert(s.EmployeId, s.Date);
        s.Id = 0; s.Employe = null; s.Source = "Saisie"; s.Statut = StatutHeuresSup.Demandee; s.DecidePar = null; s.DecideLe = null; s.CreePar = Login; s.CreeLe = DateTime.UtcNow;
        db.HeuresSupSaisies.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    [HttpPut("{id:int}")]
    public async Task<HeuresSupSaisie> Modifier(int id, HeuresSupSaisie s)
    {
        var h = await db.HeuresSupSaisies.FindAsync(id) ?? throw new ErreurMetier("Saisie introuvable.");
        await Ouvert(h.EmployeId, h.Date);
        await Ouvert(h.EmployeId, s.Date);
        if (s.Heures <= 0 || s.Heures > 24) throw new ErreurMetier("Nombre d'heures entre 0 et 24.");
        var etaitApprouvee = h.Statut == StatutHeuresSup.Approuvee;
        h.Date = s.Date; h.Heures = s.Heures; h.Categorie = s.Categorie; h.Majoration = s.Majoration; h.Motif = s.Motif;
        // Une heure approuvée modifiée repasse à approuver
        if (etaitApprouvee) { h.Statut = StatutHeuresSup.Demandee; h.DecidePar = null; h.DecideLe = null; }
        await db.SaveChangesAsync();
        if (etaitApprouvee) await paie.RecalculerBrouillons(h.EmployeId, h.Date, h.Date, Login);
        return h;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var h = await db.HeuresSupSaisies.FindAsync(id) ?? throw new ErreurMetier("Saisie introuvable.");
        await Ouvert(h.EmployeId, h.Date);
        db.HeuresSupSaisies.Remove(h);
        await db.SaveChangesAsync();
        if (h.Statut == StatutHeuresSup.Approuvee) await paie.RecalculerBrouillons(h.EmployeId, h.Date, h.Date, Login);
        return NoContent();
    }

    /// <summary>Approuver ou refuser des heures sup. ; les bulletins en brouillon concernés sont recalculés.</summary>
    [HttpPost("decider"), Droit(ActionDroit.Modifier)]
    public async Task<object> Decider(DecisionHeuresSup d)
    {
        var l = await db.HeuresSupSaisies.Where(x => d.Ids.Contains(x.Id)).ToListAsync();
        foreach (var h in l) await Ouvert(h.EmployeId, h.Date);
        foreach (var h in l)
        {
            h.Statut = d.Approuver ? StatutHeuresSup.Approuvee : StatutHeuresSup.Refusee;
            h.DecidePar = Login; h.DecideLe = DateTime.UtcNow; h.CommentaireDecision = d.Commentaire;
        }
        await db.SaveChangesAsync();
        foreach (var g in l.GroupBy(x => x.EmployeId))
            await paie.RecalculerBrouillons(g.Key, g.Min(x => x.Date), g.Max(x => x.Date), Login);
        return new { Nb = l.Count };
    }

    /// <summary>
    /// Reprend les heures sup. calculées par la présence du mois en saisies « à approuver » (une par jour), avec leur catégorie :
    /// jour férié, jour de repos (aucune heure prévue), heures complémentaires (régime de moins de 48 h) ou supplémentaires.
    /// </summary>
    [HttpPost("reprendre-presence"), Droit(ActionDroit.Creer)]
    public async Task<object> ReprendrePresence(MoisDto m)
    {
        var du = new DateOnly(m.Annee, m.Mois, 1); var au = du.AddMonths(1).AddDays(-1);
        var jours = await db.PresencesJour.AsNoTracking().Where(x => x.Date >= du && x.Date <= au && x.HeuresSupMin > 0).ToListAsync();
        var existants = (await db.HeuresSupSaisies.AsNoTracking().Where(x => x.Date >= du && x.Date <= au && x.Source == "Presence").Select(x => new { x.EmployeId, x.Date }).ToListAsync())
            .Select(x => (x.EmployeId, x.Date)).ToHashSet();
        var feries = (await db.JoursFeries.AsNoTracking().Where(f => f.Date >= du && f.Date <= au).Select(f => f.Date).ToListAsync()).ToHashSet();
        var rh = await presence.Parametres();
        var ids = jours.Select(x => x.EmployeId).Distinct().ToList();
        var contrats = (await db.ContratsTravail.AsNoTracking().Where(c => ids.Contains(c.EmployeId) && c.Statut != StatutContrat.Brouillon && c.DateDebut <= au).ToListAsync())
            .GroupBy(c => c.EmployeId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.DateDebut).First());
        var n = 0; var figes = 0;
        foreach (var j in jours)
        {
            if (existants.Contains((j.EmployeId, j.Date))) continue;
            if (await Verrou.MoisFige(db, j.EmployeId, m.Annee, m.Mois)) { figes++; continue; }
            var hebdo = contrats.TryGetValue(j.EmployeId, out var c) && c.HeuresHebdomadaires > 0 ? c.HeuresHebdomadaires : rh.HeuresHebdomadaires;
            var cat = feries.Contains(j.Date) ? CategorieHeuresSup.Ferie
                : j.MinutesPrevues == 0 ? CategorieHeuresSup.ReposHebdomadaire
                : hebdo < 48 ? CategorieHeuresSup.Complementaires : CategorieHeuresSup.Supplementaires;
            db.HeuresSupSaisies.Add(new HeuresSupSaisie
            {
                EmployeId = j.EmployeId, Date = j.Date, Heures = Math.Round(j.HeuresSupMin / 60m, 2), Categorie = cat, Source = "Presence",
                Motif = "Reprise de la présence", CreePar = Login,
            });
            n++;
        }
        await db.SaveChangesAsync();
        return new { Crees = n, Figes = figes };
    }
}

// ====================================================================== Sanctions disciplinaires et mises à pied
[ApiController]
[Route("api/rh/sanctions")]
[Module(Modules.Rh)]
public class SanctionsController(ErpDbContext db, PaieService paie) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    [HttpGet]
    public async Task<object> Liste(int? employeId, int? annee, TypeSanction? type, bool annulees = false) => await db.SanctionsDisciplinaires.AsNoTracking().Include(x => x.Employe)
        .Where(x => (employeId == null || x.EmployeId == employeId) && (annee == null || x.DateDecision.Year == annee) && (type == null || x.Type == type)
            && (annulees || x.Statut != StatutSanction.Annulee))
        .OrderByDescending(x => x.DateDecision).ThenByDescending(x => x.Id)
        .Select(x => new
        {
            x.Id, x.Numero, x.EmployeId, Employe = x.Employe!.Prenom + " " + x.Employe.Nom, x.Employe.Matricule, x.Type, x.DateFaits, x.Faits, x.DateDecision,
            x.DateNotification, x.Du, x.Au, x.SansSalaire, x.Statut, x.MotifAnnulation, x.Utilisateur,
        }).ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<object> Lire(int id)
    {
        var s = await db.SanctionsDisciplinaires.AsNoTracking().Include(x => x.Employe).ThenInclude(e => e!.Fonction).Include(x => x.Employe).ThenInclude(e => e!.Service)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Sanction introuvable.");
        var retenu = await db.LignesBulletin.AsNoTracking().Where(l => l.SanctionDisciplinaireId == id)
            .Join(db.BulletinsPaie, l => l.BulletinPaieId, b => b.Id, (l, b) => new { b.Annee, b.Mois, l.Retenue, l.Quantite, Valide = b.Statut == StatutBulletin.Valide }).ToListAsync();
        var anterieures = await db.SanctionsDisciplinaires.AsNoTracking().Where(x => x.EmployeId == s.EmployeId && x.Id != id && x.Statut == StatutSanction.Notifiee && x.DateDecision <= s.DateDecision)
            .OrderByDescending(x => x.DateDecision).Select(x => new { x.Id, x.Numero, x.Type, x.DateDecision }).ToListAsync();
        return new
        {
            Sanction = s, Libelle = RetenuesSalaire.Libelle(s.Type), JoursOuvrables = s.Du == null ? 0 : RetenuesSalaire.JoursOuvrables(s.Du.Value, s.Au ?? s.Du.Value),
            Retenues = retenu, Anterieures = anterieures, Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(),
        };
    }

    static void Controler(SanctionDisciplinaire s)
    {
        if (string.IsNullOrWhiteSpace(s.Faits)) throw new ErreurMetier("Décrivez les faits reprochés.");
        if (s.EstMiseAPied)
        {
            if (s.Du == null) throw new ErreurMetier("Indiquez la date de début de la mise à pied.");
            s.Au ??= s.Du;
            if (s.Au < s.Du) throw new ErreurMetier("La fin de la mise à pied précède son début.");
            if (s.Au.Value.DayNumber - s.Du.Value.DayNumber > 92) throw new ErreurMetier("Mise à pied de plus de trois mois : vérifiez les dates.");
        }
        else { s.Du = null; s.Au = null; s.SansSalaire = false; }
        if (s.DateDecision < s.DateFaits) throw new ErreurMetier("La décision précède les faits.");
    }

    [HttpPost]
    public async Task<SanctionDisciplinaire> Ajouter(SanctionDisciplinaire s)
    {
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        Controler(s);
        var an = s.DateDecision.Year;
        var n = await db.SanctionsDisciplinaires.CountAsync(x => x.DateDecision.Year == an) + 1;
        string numero;
        do numero = $"SAN{an}-{n++:0000}"; while (await db.SanctionsDisciplinaires.AnyAsync(x => x.Numero == numero));
        s.Id = 0; s.Employe = null; s.Numero = numero; s.Statut = StatutSanction.Brouillon; s.MotifAnnulation = null; s.Utilisateur = Login; s.CreeLe = DateTime.UtcNow;
        db.SanctionsDisciplinaires.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    async Task<bool> DejaPaye(int id) => await db.LignesBulletin.AnyAsync(l => l.SanctionDisciplinaireId == id
        && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide));

    [HttpPut("{id:int}")]
    public async Task<SanctionDisciplinaire> Modifier(int id, SanctionDisciplinaire s)
    {
        var x = await db.SanctionsDisciplinaires.FindAsync(id) ?? throw new ErreurMetier("Sanction introuvable.");
        if (x.Statut == StatutSanction.Annulee) throw new ErreurMetier("Sanction annulée.");
        s.EmployeId = x.EmployeId;
        Controler(s);
        var paieChange = x.Type != s.Type || x.Du != s.Du || x.Au != s.Au || x.SansSalaire != s.SansSalaire;
        if (paieChange && x.Statut == StatutSanction.Notifiee && await DejaPaye(id))
            throw new ErreurMetier("Cette mise à pied est déjà retenue sur un bulletin validé : annulez-la et créez-en une nouvelle pour changer ses dates.");
        var ancienDu = x.Du; var ancienAu = x.Au;
        x.Type = s.Type; x.DateFaits = s.DateFaits; x.Faits = s.Faits; x.DateConvocation = s.DateConvocation; x.DateEntretien = s.DateEntretien;
        x.CompteRenduEntretien = s.CompteRenduEntretien; x.DateDecision = s.DateDecision; x.Du = s.Du; x.Au = s.Au; x.SansSalaire = s.SansSalaire; x.Decision = s.Decision;
        if (x.Statut == StatutSanction.Notifiee && s.DateNotification != null) x.DateNotification = s.DateNotification;
        await db.SaveChangesAsync();
        if (paieChange && x.Statut == StatutSanction.Notifiee) await RecalculerPaie(x.EmployeId, Min(ancienDu, x.Du), Max(ancienAu, x.Au));
        return x;
    }

    /// <summary>Notifier la sanction au salarié : elle prend effet (la mise à pied sans salaire passe en paie).</summary>
    [HttpPost("{id:int}/notifier"), Droit(ActionDroit.Modifier)]
    public async Task<SanctionDisciplinaire> Notifier(int id, NotificationDto d)
    {
        var x = await db.SanctionsDisciplinaires.FindAsync(id) ?? throw new ErreurMetier("Sanction introuvable.");
        if (x.Statut != StatutSanction.Brouillon) throw new ErreurMetier("Sanction déjà notifiée ou annulée.");
        x.Statut = StatutSanction.Notifiee;
        x.DateNotification = d.Date ?? DateOnly.FromDateTime(DateTime.Today);
        await db.SaveChangesAsync();
        if (x.EstMiseAPied && x.SansSalaire) await RecalculerPaie(x.EmployeId, x.Du, x.Au);
        return x;
    }

    /// <summary>
    /// Annuler une sanction (retrait, décision de justice, mise à pied conservatoire sans suite) : une mise à pied déjà retenue sur des
    /// bulletins validés est remboursée en rappel sur le prochain mois ouvert.
    /// </summary>
    [HttpPost("{id:int}/annuler"), Droit(ActionDroit.Modifier)]
    public async Task<object> Annuler(int id, AnnulationDto d)
    {
        var x = await db.SanctionsDisciplinaires.FindAsync(id) ?? throw new ErreurMetier("Sanction introuvable.");
        if (x.Statut == StatutSanction.Annulee) throw new ErreurMetier("Sanction déjà annulée.");
        if (string.IsNullOrWhiteSpace(d.Motif)) throw new ErreurMetier("Indiquez le motif de l'annulation.");
        var etaitNotifiee = x.Statut == StatutSanction.Notifiee;
        x.Statut = StatutSanction.Annulee; x.MotifAnnulation = d.Motif;
        await db.SaveChangesAsync();
        string? message = null;
        if (etaitNotifiee && x.EstMiseAPied && x.SansSalaire)
        {
            var paye = await db.LignesBulletin.Where(l => l.SanctionDisciplinaireId == id && db.BulletinsPaie.Any(b => b.Id == l.BulletinPaieId && b.Statut == StatutBulletin.Valide))
                .SumAsync(l => (decimal?)l.Retenue) ?? 0;
            if (paye > 0)
            {
                var prm = await db.Parametres.AsNoTracking().FirstAsync();
                if (prm.PaieActive && prm.RhActive)
                {
                    var mois = await paie.AjouterRegularisation(x.EmployeId, paye, $"Rappel : annulation de la {RetenuesSalaire.Libelle(x.Type).ToLowerInvariant()} {x.Numero}", Login);
                    message = $"Rappel de {paye:0.000} sur la paie de {mois.Month:00}/{mois.Year}.";
                }
            }
            await RecalculerPaie(x.EmployeId, x.Du, x.Au);
        }
        return new { x.Id, x.Statut, Message = message };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var x = await db.SanctionsDisciplinaires.FindAsync(id) ?? throw new ErreurMetier("Sanction introuvable.");
        if (x.Statut == StatutSanction.Notifiee) throw new ErreurMetier("Une sanction notifiée s'annule (elle reste au dossier) : elle ne se supprime pas.");
        if (await db.LignesBulletin.AnyAsync(l => l.SanctionDisciplinaireId == id)) throw new ErreurMetier("Cette sanction figure sur un bulletin.");
        db.SanctionsDisciplinaires.Remove(x);
        await db.SaveChangesAsync();
        return NoContent();
    }

    static DateOnly? Min(DateOnly? a, DateOnly? b) => a == null ? b : b == null ? a : a < b ? a : b;
    static DateOnly? Max(DateOnly? a, DateOnly? b) => a == null ? b : b == null ? a : a > b ? a : b;

    async Task RecalculerPaie(int employeId, DateOnly? du, DateOnly? au)
    {
        if (du == null) return;
        await paie.RecalculerBrouillons(employeId, du.Value, au ?? du.Value, Login);
    }
}
