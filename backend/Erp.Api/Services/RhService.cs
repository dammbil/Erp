using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record DemandeAbsenceSaisie(int EmployeId, int TypeAbsenceId, DateOnly Du, DateOnly Au, bool DebutApresMidi, bool FinMatin, decimal? Heures, string? Motif);
public record RuptureContrat(DateOnly Date, string Motif, int PreavisJours, bool SortieEmploye);
public record ChangementSalaire(decimal SalaireBase, string? TypeSalaire, decimal TauxHoraire, DateOnly DateEffet, string? Motif, bool Rappel = true);
public record SoldeConges(int EmployeId, decimal Initial, DateOnly Depuis, decimal Acquis, decimal Pris, decimal Ajustements, decimal EnAttente, decimal Solde);

/// <summary>
/// Ressources humaines : dossiers des employés, contrats (activation, renouvellement, avenant, rupture, alertes d'échéance),
/// soldes de congés (initial + acquis par mois − pris + ajustements) et circuit des demandes de congé / absence.
/// </summary>
public class RhService(ErpDbContext db, SequenceService sequences, PresenceService presence)
{
    public async Task VerifierActif()
    {
        if (!await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive))
            throw new ErreurMetier("Le module Ressources humaines est désactivé (Administration › Modules).");
    }

    public async Task<ParametresRh> Parametres() => await presence.Parametres();

    /// <summary>Matricule suivant : préfixe + numéro à 4 chiffres après le plus grand matricule numérique existant.</summary>
    public async Task<string> MatriculeSuivant()
    {
        var prefixe = (await Parametres()).PrefixeMatricule ?? "";
        var existants = await db.Employes.AsNoTracking().Select(e => e.Matricule).ToListAsync();
        var max = existants.Where(m => m.StartsWith(prefixe)).Select(m => int.TryParse(m[prefixe.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"{prefixe}{max + 1:0000}";
    }

    // ------------------------------------------------------------------ Salaires
    /// <summary>
    /// Changement de salaire daté : l'historique garde chaque salaire avec sa date d'effet (le salaire d'embauche est
    /// enregistré au premier changement) ; la fiche porte le salaire le plus récent.
    /// </summary>
    public async Task<HistoriqueSalaire> ChangerSalaire(int employeId, ChangementSalaire c, string login, int? contratId = null)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == employeId) ?? throw new ErreurMetier("Employé introuvable.");
        var type = string.IsNullOrWhiteSpace(c.TypeSalaire) ? e.TypeSalaire ?? "Mensuel" : c.TypeSalaire;
        if (c.SalaireBase < 0 || c.TauxHoraire < 0) throw new ErreurMetier("Montants négatifs interdits.");
        if (type == "Horaire" ? c.TauxHoraire <= 0 && c.SalaireBase <= 0 : c.SalaireBase <= 0) throw new ErreurMetier("Indiquez le nouveau salaire.");
        if (c.DateEffet < e.DateEmbauche) throw new ErreurMetier($"La date d'effet précède l'embauche ({e.DateEmbauche:dd/MM/yyyy}).");
        if (c.DateEffet > DateOnly.FromDateTime(DateTime.Today).AddYears(1)) throw new ErreurMetier("Date d'effet trop lointaine.");
        var hist = await db.HistoriquesSalaire.Where(h => h.EmployeId == employeId).OrderBy(h => h.DateEffet).ToListAsync();
        if (hist.Count == 0 && c.DateEffet > e.DateEmbauche && (e.SalaireBase > 0 || e.TauxHoraire > 0))
        {
            // Premier changement : le salaire jusque-là en vigueur devient la première ligne d'historique
            var initial = new HistoriqueSalaire { EmployeId = employeId, DateEffet = e.DateEmbauche, SalaireBase = e.SalaireBase, TypeSalaire = e.TypeSalaire ?? "Mensuel",
                TauxHoraire = e.TauxHoraire, Motif = "Salaire à l'embauche", Utilisateur = login };
            db.HistoriquesSalaire.Add(initial);
            hist.Add(initial);
        }
        var h = hist.FirstOrDefault(x => x.DateEffet == c.DateEffet);
        if (h == null) { h = new HistoriqueSalaire { EmployeId = employeId, DateEffet = c.DateEffet }; db.HistoriquesSalaire.Add(h); hist.Add(h); }
        h.SalaireBase = c.SalaireBase; h.TypeSalaire = type; h.TauxHoraire = c.TauxHoraire; h.Motif = c.Motif?.Trim(); h.Utilisateur = login; h.CreeLe = DateTime.UtcNow;
        h.ContratTravailId = contratId ?? h.ContratTravailId;
        // La fiche porte le salaire de la date d'effet la plus récente
        var recent = hist.OrderBy(x => x.DateEffet).Last();
        e.SalaireBase = recent.SalaireBase; e.TypeSalaire = recent.TypeSalaire; e.TauxHoraire = recent.TauxHoraire;
        await db.SaveChangesAsync();
        return h;
    }

    /// <summary>
    /// Correction d'une ligne d'historique (date d'effet, type, montants, motif). Renvoie la plus ancienne des deux dates d'effet
    /// (avant / après) : la paie est recalculée à partir de ce mois.
    /// </summary>
    public async Task<DateOnly> ModifierSalaire(int id, ChangementSalaire c, string login)
    {
        var h = await db.HistoriquesSalaire.FindAsync(id) ?? throw new ErreurMetier("Ligne d'historique introuvable.");
        var e = await db.Employes.FirstAsync(x => x.Id == h.EmployeId);
        var type = string.IsNullOrWhiteSpace(c.TypeSalaire) ? h.TypeSalaire ?? e.TypeSalaire ?? "Mensuel" : c.TypeSalaire;
        if (c.SalaireBase < 0 || c.TauxHoraire < 0) throw new ErreurMetier("Montants négatifs interdits.");
        if (type == "Horaire" ? c.TauxHoraire <= 0 && c.SalaireBase <= 0 : c.SalaireBase <= 0) throw new ErreurMetier("Indiquez le salaire.");
        if (c.DateEffet != h.DateEffet)
        {
            if (c.DateEffet < e.DateEmbauche) throw new ErreurMetier($"La date d'effet précède l'embauche ({e.DateEmbauche:dd/MM/yyyy}).");
            if (c.DateEffet > DateOnly.FromDateTime(DateTime.Today).AddYears(1)) throw new ErreurMetier("Date d'effet trop lointaine.");
            if (await db.HistoriquesSalaire.AnyAsync(x => x.EmployeId == h.EmployeId && x.Id != id && x.DateEffet == c.DateEffet))
                throw new ErreurMetier($"Un autre salaire prend déjà effet le {c.DateEffet:dd/MM/yyyy} : modifiez cette ligne-là.");
        }
        var depuis = c.DateEffet < h.DateEffet ? c.DateEffet : h.DateEffet;
        h.DateEffet = c.DateEffet; h.SalaireBase = c.SalaireBase; h.TypeSalaire = type; h.TauxHoraire = c.TauxHoraire; h.Motif = c.Motif?.Trim();
        h.Utilisateur = login; h.CreeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var recent = await db.HistoriquesSalaire.Where(x => x.EmployeId == h.EmployeId).OrderBy(x => x.DateEffet).LastAsync();
        e.SalaireBase = recent.SalaireBase; e.TypeSalaire = recent.TypeSalaire; e.TauxHoraire = recent.TauxHoraire;
        await db.SaveChangesAsync();
        return depuis;
    }

    public async Task SupprimerSalaire(int id)
    {
        var h = await db.HistoriquesSalaire.FindAsync(id) ?? throw new ErreurMetier("Ligne d'historique introuvable.");
        var hist = await db.HistoriquesSalaire.Where(x => x.EmployeId == h.EmployeId).OrderBy(x => x.DateEffet).ToListAsync();
        // La plus ancienne ligne peut partir s'il en reste une autre : celle-ci s'applique alors depuis l'embauche
        if (hist.Count <= 1) throw new ErreurMetier("C'est le seul salaire de l'employé : modifiez-le plutôt que de le supprimer.");
        // Les bulletins en brouillon sont recalculés ; l'écart des mois validés passe en rappel (AppliquerChangementSalaire)
        db.HistoriquesSalaire.Remove(h);
        hist.Remove(h);
        var e = await db.Employes.FirstAsync(x => x.Id == h.EmployeId);
        var recent = hist.Last();
        e.SalaireBase = recent.SalaireBase; e.TypeSalaire = recent.TypeSalaire; e.TauxHoraire = recent.TauxHoraire;
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Contrats
    public async Task<string> NumeroContrat() => await sequences.Suivant("CTR", DateOnly.FromDateTime(DateTime.Today));

    /// <summary>
    /// Activation : le contrat devient le contrat en vigueur, le précédent est terminé (sauf avenant qui le complète),
    /// et la fiche de l'employé reprend service, fonction, catégorie, échelon et salaire.
    /// </summary>
    public async Task<ContratTravail> Activer(int id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await db.ContratsTravail.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContrat.Brouillon) throw new ErreurMetier("Seul un contrat en brouillon peut être activé.");
        if (c.DateFin != null && c.DateFin < c.DateDebut) throw new ErreurMetier("La date de fin précède la date de début.");
        if (c.Type is TypeContrat.Cdd or TypeContrat.Sivp or TypeContrat.Karama or TypeContrat.Stage or TypeContrat.Saisonnier or TypeContrat.Interim or TypeContrat.Chantier
            && c.DateFin == null) throw new ErreurMetier("Un contrat à durée déterminée doit avoir une date de fin.");
        var e = await db.Employes.FirstAsync(x => x.Id == c.EmployeId);
        if (e.Statut == StatutEmploye.Sorti) throw new ErreurMetier("L'employé est sorti : réintégrez-le avant d'activer un contrat.");
        if (!c.Avenant)
            foreach (var autre in await db.ContratsTravail.Where(x => x.EmployeId == c.EmployeId && x.Id != c.Id && x.Statut == StatutContrat.Actif).ToListAsync())
            {
                autre.Statut = StatutContrat.Termine;
                if (autre.DateFin == null || autre.DateFin >= c.DateDebut) autre.DateFin = c.DateDebut.AddDays(-1);
            }
        c.Statut = StatutContrat.Actif;
        c.SigneLe ??= DateOnly.FromDateTime(DateTime.Today);
        if (c.ServiceId != null) e.ServiceId = c.ServiceId;
        if (c.FonctionId != null) e.FonctionId = c.FonctionId;
        if (!string.IsNullOrWhiteSpace(c.Categorie)) e.Categorie = c.Categorie;
        if (!string.IsNullOrWhiteSpace(c.Echelon)) e.Echelon = c.Echelon;
        if (!string.IsNullOrWhiteSpace(c.LieuTravail)) e.LieuTravail = c.LieuTravail;
        await db.SaveChangesAsync();
        // Salaire du contrat (ou de l'avenant) : historisé à sa date de début
        if (c.SalaireBase > 0 && c.SalaireBase != e.SalaireBase)
            await ChangerSalaire(e.Id, new ChangementSalaire(c.SalaireBase, e.TypeSalaire, e.TauxHoraire, c.DateDebut < e.DateEmbauche ? e.DateEmbauche : c.DateDebut,
                $"{(c.Avenant ? "Avenant" : "Contrat")} {c.Numero}"), c.Utilisateur ?? "", c.Id);
        await tx.CommitAsync();
        return c;
    }

    /// <summary>Renouvellement (ou avenant) : nouveau contrat en brouillon repris du contrat d'origine, qui démarre au lendemain de sa fin.</summary>
    public async Task<ContratTravail> Renouveler(int id, bool avenant, string login)
    {
        var c = await db.ContratsTravail.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut is StatutContrat.Brouillon or StatutContrat.Resilie) throw new ErreurMetier("Renouvellement possible depuis un contrat actif ou terminé.");
        var debut = avenant ? DateOnly.FromDateTime(DateTime.Today) : (c.DateFin?.AddDays(1) ?? DateOnly.FromDateTime(DateTime.Today));
        int? duree = c.DateFin is DateOnly f ? f.DayNumber - c.DateDebut.DayNumber : null;
        var n = new ContratTravail
        {
            Numero = await NumeroContrat(), EmployeId = c.EmployeId, Type = c.Type, Statut = StatutContrat.Brouillon, ContratPrecedentId = c.Id, Avenant = avenant,
            DateDebut = debut, DateFin = avenant ? c.DateFin : duree != null ? debut.AddDays(duree.Value) : null,
            ServiceId = c.ServiceId, FonctionId = c.FonctionId, Categorie = c.Categorie, Echelon = c.Echelon, SalaireBase = c.SalaireBase,
            HeuresHebdomadaires = c.HeuresHebdomadaires, LieuTravail = c.LieuTravail, Avantages = c.Avantages, Clauses = c.Clauses, PreavisJours = c.PreavisJours,
            Notes = avenant ? $"Avenant au contrat {c.Numero}" : $"Renouvellement du contrat {c.Numero}", Utilisateur = login,
        };
        db.ContratsTravail.Add(n);
        await db.SaveChangesAsync();
        return n;
    }

    public async Task<ContratTravail> Rompre(int id, RuptureContrat r)
    {
        if (string.IsNullOrWhiteSpace(r.Motif)) throw new ErreurMetier("Motif de rupture obligatoire.");
        var c = await db.ContratsTravail.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContrat.Actif) throw new ErreurMetier("Seul un contrat actif peut être rompu.");
        if (r.Date < c.DateDebut) throw new ErreurMetier("La date de rupture précède le début du contrat.");
        c.Statut = StatutContrat.Resilie; c.DateRupture = r.Date; c.MotifRupture = r.Motif.Trim(); c.PreavisJours = r.PreavisJours;
        if (r.SortieEmploye)
        {
            var e = await db.Employes.FirstAsync(x => x.Id == c.EmployeId);
            e.Statut = StatutEmploye.Sorti; e.DateSortie = r.Date; e.MotifSortie = r.Motif.Trim();
        }
        await db.SaveChangesAsync();
        return c;
    }

    /// <summary>Alertes : fins de contrat, fins de période d'essai, cartes de séjour et visites médicales à échéance proche.</summary>
    public async Task<List<object>> Alertes(int? jours = null)
    {
        var j = jours ?? (await Parametres()).AlerteContratJours;
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var lim = auj.AddDays(j);
        var res = new List<object>();
        var contrats = await db.ContratsTravail.AsNoTracking().Include(c => c.Employe)
            .Where(c => c.Statut == StatutContrat.Actif && ((c.DateFin != null && c.DateFin <= lim) || (c.FinPeriodeEssai != null && c.FinPeriodeEssai >= auj && c.FinPeriodeEssai <= lim)))
            .ToListAsync();
        foreach (var c in contrats)
        {
            if (c.DateFin != null && c.DateFin <= lim)
                res.Add(new { Type = c.DateFin < auj ? "Contrat échu" : "Fin de contrat", Date = c.DateFin, EmployeId = c.EmployeId, Employe = c.Employe?.NomComplet, ContratId = (int?)c.Id, c.Numero, Grave = c.DateFin < auj });
            if (c.FinPeriodeEssai != null && c.FinPeriodeEssai >= auj && c.FinPeriodeEssai <= lim)
                res.Add(new { Type = "Fin de période d'essai", Date = c.FinPeriodeEssai, EmployeId = c.EmployeId, Employe = c.Employe?.NomComplet, ContratId = (int?)c.Id, c.Numero, Grave = false });
        }
        var emp = await db.Employes.AsNoTracking().Where(e => e.Statut != StatutEmploye.Sorti &&
            ((e.CarteSejourFin != null && e.CarteSejourFin <= lim) || (e.VisiteMedicaleProchaine != null && e.VisiteMedicaleProchaine <= lim))).ToListAsync();
        foreach (var e in emp)
        {
            if (e.CarteSejourFin != null && e.CarteSejourFin <= lim)
                res.Add(new { Type = "Carte de séjour à renouveler", Date = e.CarteSejourFin, EmployeId = e.Id, Employe = e.NomComplet, ContratId = (int?)null, Numero = (string?)null, Grave = e.CarteSejourFin < auj });
            if (e.VisiteMedicaleProchaine != null && e.VisiteMedicaleProchaine <= lim)
                res.Add(new { Type = "Visite médicale", Date = e.VisiteMedicaleProchaine, EmployeId = e.Id, Employe = e.NomComplet, ContratId = (int?)null, Numero = (string?)null, Grave = e.VisiteMedicaleProchaine < auj });
        }
        // Employés actifs sans contrat en vigueur
        var sansContrat = await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif &&
            !db.ContratsTravail.Any(c => c.EmployeId == e.Id && c.Statut == StatutContrat.Actif)).Select(e => new { e.Id, e.Prenom, e.Nom }).ToListAsync();
        foreach (var e in sansContrat)
            res.Add(new { Type = "Sans contrat actif", Date = (DateOnly?)null, EmployeId = e.Id, Employe = $"{e.Prenom} {e.Nom}", ContratId = (int?)null, Numero = (string?)null, Grave = false });
        return res;
    }

    // ------------------------------------------------------------------ Congés
    async Task<(HashSet<int> Repos, bool Samedi, HashSet<DateOnly> Feries)> Calendrier(DateOnly du, DateOnly au)
    {
        var p = await Parametres();
        var feries = (await db.JoursFeries.AsNoTracking().Where(f => f.Chome && f.Date >= du && f.Date <= au).Select(f => f.Date).ToListAsync()).ToHashSet();
        return (PresenceCalculs.JoursRepos(p.JoursRepos), p.CompterSamediConge, feries);
    }

    public async Task<decimal> JoursOuvrables(DateOnly du, DateOnly au, bool apresMidi, bool finMatin)
    {
        var (repos, samedi, feries) = await Calendrier(du, au);
        return PresenceCalculs.JoursDecomptes(du, au, repos, samedi, feries, apresMidi, finMatin);
    }

    /// <summary>Soldes de congés à une date pour une liste d'employés (tous si null).</summary>
    public async Task<List<SoldeConges>> Soldes(DateOnly? au = null, IReadOnlyCollection<int>? ids = null)
    {
        var date = au ?? DateOnly.FromDateTime(DateTime.Today);
        var p = await Parametres();
        var q = db.Employes.AsNoTracking().Where(e => e.Statut != StatutEmploye.Sorti || ids != null);
        if (ids != null) q = q.Where(e => ids.Contains(e.Id));
        var emp = await q.Select(e => new { e.Id, e.SoldeCongesInitial, e.SoldeCongesAu, e.DateEmbauche, e.DateSortie }).ToListAsync();
        var eIds = emp.Select(e => e.Id).ToList();
        var dem = await db.DemandesAbsence.AsNoTracking().Include(d => d.TypeAbsence)
            .Where(d => eIds.Contains(d.EmployeId) && d.TypeAbsence!.DecompteConges && (d.Statut == StatutDemandeAbsence.Approuvee || d.Statut == StatutDemandeAbsence.Demandee))
            .Select(d => new { d.EmployeId, d.Du, d.NbJours, d.Statut }).ToListAsync();
        var adj = await db.AjustementsConges.AsNoTracking().Where(a => eIds.Contains(a.EmployeId)).Select(a => new { a.EmployeId, a.Date, a.Jours }).ToListAsync();
        return emp.Select(e =>
        {
            var depuis = e.SoldeCongesAu ?? e.DateEmbauche;
            var fin = e.DateSortie != null && e.DateSortie < date ? e.DateSortie.Value : date;
            // Mois complets travaillés depuis la date de départ du solde
            var mois = Math.Max(0, (fin.Year - depuis.Year) * 12 + fin.Month - depuis.Month - (fin.Day < depuis.Day ? 1 : 0));
            var acquis = Montant.A3(mois * p.CongesParMois);
            var pris = dem.Where(d => d.EmployeId == e.Id && d.Statut == StatutDemandeAbsence.Approuvee && d.Du >= depuis).Sum(d => d.NbJours);
            var attente = dem.Where(d => d.EmployeId == e.Id && d.Statut == StatutDemandeAbsence.Demandee).Sum(d => d.NbJours);
            var aj = adj.Where(a => a.EmployeId == e.Id && a.Date >= depuis).Sum(a => a.Jours);
            return new SoldeConges(e.Id, e.SoldeCongesInitial, depuis, acquis, pris, aj, attente, e.SoldeCongesInitial + acquis + aj - pris);
        }).ToList();
    }

    public async Task<DemandeAbsence> EnregistrerDemande(int? id, DemandeAbsenceSaisie s, string login)
    {
        if (s.Au < s.Du) throw new ErreurMetier("La date de fin précède la date de début.");
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.EmployeId) ?? throw new ErreurMetier("Employé introuvable.");
        var type = await db.TypesAbsence.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.TypeAbsenceId) ?? throw new ErreurMetier("Type d'absence inconnu.");
        if (await db.DemandesAbsence.AnyAsync(d => d.Id != (id ?? 0) && d.EmployeId == s.EmployeId && d.Du <= s.Au && d.Au >= s.Du &&
                (d.Statut == StatutDemandeAbsence.Demandee || d.Statut == StatutDemandeAbsence.Approuvee)))
            throw new ErreurMetier("Une autre demande couvre déjà une partie de ces dates.");
        var d = id == null ? new DemandeAbsence { Numero = await sequences.Suivant("ABS", s.Du), DemandePar = login }
            : await db.DemandesAbsence.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut != StatutDemandeAbsence.Demandee) throw new ErreurMetier("Seule une demande en attente peut être modifiée.");
        d.EmployeId = e.Id; d.TypeAbsenceId = type.Id; d.Du = s.Du; d.Au = s.Au; d.DebutApresMidi = s.DebutApresMidi; d.FinMatin = s.FinMatin;
        d.Heures = s.Heures; d.Motif = s.Motif?.Trim();
        d.NbJours = await JoursOuvrables(s.Du, s.Au, s.DebutApresMidi, s.FinMatin);
        if (d.NbJours <= 0 && s.Heures is null or <= 0) throw new ErreurMetier("Aucun jour ouvrable dans la période (repos ou fériés).");
        if (id == null) db.DemandesAbsence.Add(d);
        await db.SaveChangesAsync();
        return d;
    }

    /// <summary>Décision : approuver (contrôle du solde pour un congé décompté, sauf <paramref name="forcer"/>), refuser ou annuler ; la présence de la période est recalculée.</summary>
    public async Task<DemandeAbsence> Decider(int id, StatutDemandeAbsence statut, string? reponse, bool forcer, string login)
    {
        var d = await db.DemandesAbsence.Include(x => x.TypeAbsence).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        if (statut == StatutDemandeAbsence.Approuvee || statut == StatutDemandeAbsence.Refusee)
        {
            if (d.Statut != StatutDemandeAbsence.Demandee) throw new ErreurMetier("La demande a déjà été traitée.");
        }
        else if (statut == StatutDemandeAbsence.Annulee)
        {
            if (d.Statut is StatutDemandeAbsence.Annulee or StatutDemandeAbsence.Refusee) throw new ErreurMetier("Demande déjà close.");
        }
        else throw new ErreurMetier("Décision invalide.");
        var emp = await db.Employes.AsNoTracking().FirstAsync(e => e.Id == d.EmployeId);
        if (d.Statut == StatutDemandeAbsence.Approuvee || statut == StatutDemandeAbsence.Approuvee)
            for (var m = new DateOnly(d.Du.Year, d.Du.Month, 1); m <= d.Au; m = m.AddMonths(1)) await presence.VerifierOuvert(m, emp.ServiceId);
        if (statut == StatutDemandeAbsence.Approuvee && d.TypeAbsence!.DecompteConges && !forcer)
        {
            var solde = (await Soldes(d.Au, [d.EmployeId]))[0];
            var dispo = solde.Solde;
            if (dispo < d.NbJours) throw new ErreurMetier($"Solde de congés insuffisant ({dispo:0.##} j disponibles pour {d.NbJours:0.##} j demandés) : approuvez en forçant pour l'accepter.");
        }
        var recalcul = d.Statut == StatutDemandeAbsence.Approuvee || statut == StatutDemandeAbsence.Approuvee;
        d.Statut = statut; d.Reponse = reponse?.Trim(); d.TraitePar = login; d.TraiteLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fin = d.Au < auj ? d.Au : auj;
        if (recalcul && d.Du <= fin) await presence.Calculer(d.Du, fin, [d.EmployeId]);
        return d;
    }
}
