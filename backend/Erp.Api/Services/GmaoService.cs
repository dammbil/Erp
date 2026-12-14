using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public class ConflitGmao(string message) : Exception(message);

public record PieceRechangeSaisie(int ArticleId, decimal Quantite, string? Notes = null);
public record EquipementSaisie(string? Code, string? Designation, int DepotId, int? FamilleId = null, int? ParentId = null, string? Localisation = null,
    CriticiteEquipement Criticite = CriticiteEquipement.B, string? Fabricant = null, string? Modele = null, string? NumeroSerie = null,
    int? AnneeFabrication = null, string? CaracteristiquesTechniques = null, DateOnly? DateAcquisition = null, int? FournisseurId = null,
    int? FactureAchatId = null, string? ReferenceAcquisition = null, decimal CoutAcquisition = 0, DateOnly? DateMiseEnService = null,
    DateOnly? FinGarantie = null, int? DureeVieAnnees = null, decimal ValeurRemplacement = 0, string? UniteCompteur = null,
    decimal? CompteurInitial = null, int? ResponsableId = null, string? Notes = null, List<PieceRechangeSaisie>? Pieces = null, int Version = 0);
public record StatutEquipementSaisie(StatutEquipement Statut, int Version);
public record ReformeSaisie(DateOnly Date, string? Motif, decimal? ValeurCession, int Version);
public record ReleveSaisie(decimal Valeur, DateTime? Date = null, string? Notes = null);
public record FamilleEquipementSaisie(string? Code, string? Libelle, string? Description = null, bool Actif = true);
public record CodeDefaillanceSaisie(TypeCodeDefaillance Type, string? Code, string? Libelle, bool Actif = true);
public record TacheSaisie(string? Libelle, string? ValeurAttendue = null, bool Obligatoire = true);
public record PiecePrevueSaisie(int ArticleId, decimal Quantite);
public record PlanSaisie(string? Code, string? Libelle, int EquipementId, TypeMaintenance Type, PeriodiciteMaintenance Periodicite, decimal Intervalle,
    DateOnly? ProchaineDate = null, decimal? ProchainCompteur = null, decimal Anticipation = 7, decimal DureeEstimeeHeures = 1,
    PrioriteMaintenance Priorite = PrioriteMaintenance.Normale, int? TechnicienId = null, string? Instructions = null, bool Actif = true,
    List<TacheSaisie>? Taches = null, List<PiecePrevueSaisie>? Pieces = null, int Version = 0);
public record DemandeInterventionSaisie(int EquipementId, string? Description, PrioriteMaintenance Priorite = PrioriteMaintenance.Normale, bool EquipementArrete = false, DateTime? Date = null);
public record DecisionDemandeSaisie(bool Accepter, string? Motif = null, int? TechnicienId = null, DateOnly? DatePrevue = null, TypeMaintenance Type = TypeMaintenance.CorrectiveCurative);
public record OrdreTravailSaisie(string? Titre, TypeMaintenance Type, PrioriteMaintenance Priorite, int EquipementId, DateOnly DatePrevue,
    decimal DureeEstimeeHeures = 1, int? TechnicienId = null, string? Description = null, bool Defaillance = false, DateTime? ArretDebut = null,
    List<TacheSaisie>? Taches = null, string? Notes = null, int Version = 0);
public record RealisationSaisie(int Version, DateTime? Debut = null, DateTime? Fin = null, DateTime? ArretDebut = null, DateTime? ArretFin = null,
    bool Defaillance = false, int? ModeDefaillanceId = null, int? CauseDefaillanceId = null, int? MecanismeDefaillanceId = null, int? ActionId = null,
    string? Diagnostic = null, string? TravauxRealises = null, decimal? CompteurReleve = null);
public record EtatOrdreSaisie(int Version, StatutOrdreTravail Statut, string? Motif = null);
/// <summary>Réception des travaux par le demandeur : validation (satisfaction 1 à 5, avis) ou refus motivé qui rouvre l'ordre.</summary>
public record ValidationTravauxSaisie(bool Accepter, int? Satisfaction = null, string? Commentaire = null);
public record TacheOtSaisie(bool Faite, string? Resultat = null, bool NonConforme = false);
public record MainOeuvreSaisie(int? EmployeId, string? Intervenant, DateOnly Date, decimal Heures, decimal? TauxHoraire = null);
public record PieceOtSaisie(int ArticleId, int DepotId, decimal Quantite, int? LotStockId = null, int? ZoneId = null, string? NumerosSerie = null, bool Consommer = false);
public record CoutExterneSaisie(int? FournisseurId, string? Libelle, decimal MontantHt, DateOnly Date, string? Reference = null);

/// <summary>
/// GMAO : cycle de vie des équipements (acquisition, exploitation, maintenance, réforme), maintenance préventive par
/// plans (calendrier ou compteur), corrective par demandes d'intervention, ordres de travail avec tâches, temps,
/// pièces sorties du stock, prestations externes et diagnostic codifié (ISO 14224), indicateurs EN 15341.
/// </summary>
public class GmaoService(ErpDbContext db, AccesDepots acces, Droits droits, SequenceService sequences, StockService stock, ImmobilisationService immobilisations)
{
    static DateOnly AujourdHui => DateOnly.FromDateTime(DateTime.Today);

    // ───────────── Contrôles communs ─────────────

    public async Task VerifierActif()
    {
        if (!await db.Parametres.AsNoTracking().Select(p => p.GmaoActive).FirstAsync())
            throw new ErreurMetier("Le module GMAO est désactivé (Administration › Modules).");
    }
    async Task Autoriser(ActionDroit action, string module = Modules.Gmao)
    {
        await VerifierActif();
        await droits.Exiger(module, action);
    }
    async Task DepotAutorise(int id)
    {
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(id)) throw new ErreurDroit("Ce site (dépôt) ne vous est pas affecté.");
    }
    async Task<IQueryable<Equipement>> EquipementsVisibles()
    {
        var ids = await acces.Depots();
        var q = db.Equipements.AsQueryable();
        return ids == null ? q : q.Where(e => ids.Contains(e.DepotId));
    }
    static string? Texte(string? v, int longueur, string champ)
    {
        var t = v?.Trim();
        if (t?.Length > longueur) throw new ErreurMetier($"{champ} : {longueur} caractères maximum.");
        return string.IsNullOrEmpty(t) ? null : t;
    }
    static string Obligatoire(string? v, int longueur, string champ) => Texte(v, longueur, champ) ?? throw new ErreurMetier($"{champ} est obligatoire.");
    static void Version(int attendue, int actuelle)
    {
        if (attendue != 0 && attendue != actuelle) throw new ConflitGmao("Cet élément a été modifié entre-temps. Actualisez avant de recommencer.");
    }
    static void Positif(decimal v, string champ, bool strict = false)
    {
        if (v < 0 || (strict && v == 0) || v > 999999999m) throw new ErreurMetier($"{champ} : valeur {(strict ? "positive" : "positive ou nulle")} attendue.");
    }
    static string NomEmploye(Employe? e) => e == null ? "" : $"{e.Prenom} {e.Nom}".Trim();

    async Task<Equipement> EquipementModifiable(int id)
    {
        var e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Équipement introuvable.");
        await DepotAutorise(e.DepotId);
        return e;
    }

    async Task<OrdreTravail> Ordre(int id, bool complet = true)
    {
        var q = db.OrdresTravail.AsQueryable();
        if (complet) q = q.Include(o => o.Taches).Include(o => o.MainOeuvre).Include(o => o.Pieces).Include(o => o.CoutsExternes);
        var o = await q.Include(o => o.Equipement).FirstOrDefaultAsync(o => o.Id == id) ?? throw new ErreurMetier("Ordre de travail introuvable.");
        await DepotAutorise(o.Equipement!.DepotId);
        return o;
    }
    static void Ouvert(OrdreTravail o)
    {
        if (!GmaoCalculs.EstOuvert(o.Statut)) throw new ErreurMetier("Cet ordre de travail est terminé, clôturé ou annulé : il n'est plus modifiable.");
    }
    void Toucher(OrdreTravail o) { o.Version++; o.ModifieLe = DateTime.UtcNow; o.ModifiePar = acces.Login; }

    /// <summary>État de l'équipement selon ses ordres ouverts : en maintenance si un ordre en cours l'arrête, en panne si un arrêt n'est pas levé.</summary>
    async Task MajStatutEquipement(int equipementId)
    {
        var e = await db.Equipements.FirstAsync(x => x.Id == equipementId);
        if (e.Statut is StatutEquipement.Reforme or StatutEquipement.Arrete) return;
        var ouverts = await db.OrdresTravail.Where(o => o.EquipementId == equipementId && o.ArretDebut != null && o.ArretFin == null
            && o.Statut != StatutOrdreTravail.Annule && o.Statut != StatutOrdreTravail.Cloture && o.Statut != StatutOrdreTravail.Termine)
            .Select(o => o.Statut).ToListAsync();
        var demandeArret = await db.DemandesIntervention.AnyAsync(d => d.EquipementId == equipementId && d.EquipementArrete && d.Statut == StatutDemandeIntervention.Nouvelle);
        e.Statut = ouverts.Any(s => s == StatutOrdreTravail.EnCours) ? StatutEquipement.EnMaintenance
            : ouverts.Count > 0 || demandeArret ? StatutEquipement.EnPanne : StatutEquipement.EnService;
    }

    // ───────────── Contexte et tableau de bord ─────────────

    /// <summary>Lecture permise au module GMAO ou aux demandes d'intervention (le demandeur choisit l'équipement en panne).</summary>
    async Task LectureGmaoOuDemandes()
    {
        await VerifierActif();
        if (!await droits.Peut(Modules.Gmao, ActionDroit.Lire) && !await droits.Peut(Modules.GmaoDemandes, ActionDroit.Lire))
            await droits.Exiger(Modules.Gmao, ActionDroit.Lire);
    }

    public async Task<object> Contexte()
    {
        await LectureGmaoOuDemandes();
        var ids = await acces.Depots();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        return new
        {
            Familles = await db.FamillesEquipement.AsNoTracking().OrderBy(f => f.Code).Select(f => new { f.Id, f.Code, f.Libelle, f.Description, f.Actif }).ToListAsync(),
            Codes = await db.CodesDefaillance.AsNoTracking().OrderBy(c => c.Type).ThenBy(c => c.Code).Select(c => new { c.Id, Type = c.Type.ToString(), c.Code, c.Libelle, c.Actif }).ToListAsync(),
            Techniciens = await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif).OrderBy(e => e.Nom).ThenBy(e => e.Prenom)
                .Select(e => new { e.Id, e.Matricule, Libelle = e.Prenom + " " + e.Nom, TauxHoraire = e.TauxHoraire > 0 ? e.TauxHoraire : p.GmaoTauxHoraire }).ToListAsync(),
            Depots = await db.Depots.AsNoTracking().Where(d => d.Actif && !d.Virtuel && (ids == null || ids.Contains(d.Id))).OrderBy(d => d.Libelle)
                .Select(d => new { d.Id, d.Code, d.Libelle }).ToListAsync(),
            Parametres = new { p.GmaoHeuresParJour, p.GmaoTauxHoraire, p.GmaoCodesObligatoires },
        };
    }

    public async Task<object> TableauDeBord(int? depotId)
    {
        await Autoriser(ActionDroit.Lire);
        var eq = (await EquipementsVisibles()).AsNoTracking();
        if (depotId != null) eq = eq.Where(e => e.DepotId == depotId);
        var idsEq = eq.Select(e => e.Id);
        var ots = db.OrdresTravail.AsNoTracking().Where(o => idsEq.Contains(o.EquipementId));
        var j = AujourdHui;
        var ouverts = ots.Where(o => o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces);
        var parStatut = await eq.Where(e => e.Statut != StatutEquipement.Reforme).GroupBy(e => e.Statut).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        var parStatutListe = parStatut.Select(x => new { Statut = x.Key.ToString(), x.N }).ToList();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        // Indicateurs des 12 derniers mois sur le parc en service
        var fin = DateTime.Today.AddDays(1);
        var debut = fin.AddMonths(-12);
        var nbEq = await eq.CountAsync(e => e.Statut != StatutEquipement.Reforme);
        var arrets = await ots.Where(o => o.ArretDebut != null && o.Statut != StatutOrdreTravail.Annule && o.ArretDebut < fin && (o.ArretFin == null || o.ArretFin > debut))
            .Select(o => new ArretEquipement(o.ArretDebut!.Value, o.ArretFin, o.Defaillance)).ToListAsync();
        var pannesSansArret = await ots.CountAsync(o => o.Defaillance && o.ArretDebut == null && o.Statut != StatutOrdreTravail.Annule && o.CreeLe >= debut);
        var kpi = GmaoCalculs.Indicateurs(arrets.Concat(Enumerable.Range(0, pannesSansArret).Select(_ => new ArretEquipement(fin.AddSeconds(-1), fin))),
            debut, fin, p.GmaoHeuresParJour, Math.Max(1, nbEq));
        var debutMois = new DateOnly(j.Year, j.Month, 1);
        var clotures = ots.Where(o => o.Statut == StatutOrdreTravail.Cloture || o.Statut == StatutOrdreTravail.Termine);
        var coutsMois = await clotures.Where(o => o.Fin != null && o.Fin >= debutMois.ToDateTime(TimeOnly.MinValue))
            .GroupBy(o => o.Type).Select(g => new { g.Key, Cout = g.Sum(o => o.CoutTotal), N = g.Count() }).ToListAsync();
        var coutsMoisListe = coutsMois.Select(x => new { Type = x.Key.ToString(), x.Cout, x.N }).ToList();
        var plans = await db.PlansMaintenance.AsNoTracking().Include(x => x.Equipement).Where(x => x.Actif && idsEq.Contains(x.EquipementId)).ToListAsync();
        var plansOuverts = await ouverts.Where(o => o.PlanId != null).Select(o => o.PlanId!.Value).ToListAsync();
        var aGenerer = plans.Count(x => !plansOuverts.Contains(x.Id) && GmaoCalculs.AGenerer(x, j, x.Equipement!.Compteur));
        var enRetardPlans = plans.Count(x => GmaoCalculs.EnRetard(x, j, x.Equipement!.Compteur));
        var top = await ots.Where(o => o.Defaillance && o.Statut != StatutOrdreTravail.Annule && o.CreeLe >= debut)
            .GroupBy(o => new { o.EquipementId, o.Equipement!.Code, o.Equipement.Designation })
            .Select(g => new { g.Key.EquipementId, g.Key.Code, g.Key.Designation, Pannes = g.Count(), Cout = g.Sum(o => o.CoutTotal) })
            .OrderByDescending(x => x.Pannes).ThenByDescending(x => x.Cout).Take(5).ToListAsync();
        var urgents = await ouverts.Where(o => o.Priorite == PrioriteMaintenance.Urgente || o.Priorite == PrioriteMaintenance.Haute)
            .OrderBy(o => o.Priorite).ThenBy(o => o.DatePrevue).Take(8)
            .Select(o => new { o.Id, o.Numero, o.Titre, Priorite = o.Priorite.ToString(), Statut = o.Statut.ToString(), o.DatePrevue, Equipement = o.Equipement!.Code + " — " + o.Equipement.Designation }).ToListAsync();
        var preventifsTotal = await ots.CountAsync(o => o.CreeLe >= debut && o.Statut != StatutOrdreTravail.Annule
            && (o.Type == TypeMaintenance.PreventiveSystematique || o.Type == TypeMaintenance.PreventiveConditionnelle || o.Type == TypeMaintenance.Reglementaire));
        var correctifsTotal = await ots.CountAsync(o => o.CreeLe >= debut && o.Statut != StatutOrdreTravail.Annule
            && (o.Type == TypeMaintenance.CorrectiveCurative || o.Type == TypeMaintenance.CorrectivePalliative));
        return new
        {
            Equipements = nbEq, ParStatut = parStatutListe,
            OrdresOuverts = await ouverts.CountAsync(),
            OrdresEnRetard = await ouverts.CountAsync(o => o.DatePrevue < j),
            HeuresBacklog = await ouverts.SumAsync(o => (decimal?)o.DureeEstimeeHeures) ?? 0,
            DemandesNouvelles = await db.DemandesIntervention.AsNoTracking().CountAsync(d => d.Statut == StatutDemandeIntervention.Nouvelle && idsEq.Contains(d.EquipementId)),
            PlansAGenerer = aGenerer, PlansEnRetard = enRetardPlans,
            GarantiesProches = await eq.Where(e => e.FinGarantie != null && e.FinGarantie >= j && e.FinGarantie <= j.AddDays(60) && e.Statut != StatutEquipement.Reforme)
                .OrderBy(e => e.FinGarantie).Select(e => new { e.Id, e.Code, e.Designation, e.FinGarantie }).ToListAsync(),
            Indicateurs = kpi,
            PartPreventif = preventifsTotal + correctifsTotal == 0 ? (decimal?)null : Math.Round(100m * preventifsTotal / (preventifsTotal + correctifsTotal), 1),
            CoutsMois = coutsMoisListe, TopPannes = top, Urgents = urgents,
            AlarmesActives = await db.EvenementsEquipement.AsNoTracking().CountAsync(e => e.Active && e.Niveau != NiveauAlarme.Information && idsEq.Contains(e.EquipementId)),
            Connexions = await db.ConnexionsEquipement.AsNoTracking().CountAsync(c => c.Actif && idsEq.Contains(c.EquipementId)),
        };
    }

    // ───────────── Équipements ─────────────

    public async Task<object> Equipements(int? depotId, StatutEquipement? statut, int? familleId, CriticiteEquipement? criticite, string? q, bool inclureReformes = false)
    {
        await LectureGmaoOuDemandes();
        var r = (await EquipementsVisibles()).AsNoTracking();
        if (depotId != null) r = r.Where(e => e.DepotId == depotId);
        if (statut != null) r = r.Where(e => e.Statut == statut);
        else if (!inclureReformes) r = r.Where(e => e.Statut != StatutEquipement.Reforme);
        if (familleId != null) r = r.Where(e => e.FamilleId == familleId);
        if (criticite != null) r = r.Where(e => e.Criticite == criticite);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            r = r.Where(e => e.Code.ToLower().Contains(t) || e.Designation.ToLower().Contains(t) || (e.NumeroSerie ?? "").ToLower().Contains(t)
                || (e.Localisation ?? "").ToLower().Contains(t) || (e.Fabricant ?? "").ToLower().Contains(t));
        }
        var j = AujourdHui;
        return await r.OrderBy(e => e.Code).Take(2000).Select(e => new
        {
            e.Id, e.Code, e.Designation, Famille = e.Famille == null ? null : e.Famille.Libelle, e.DepotId,
            Depot = db.Depots.Where(d => d.Id == e.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            e.Localisation, Criticite = e.Criticite.ToString(), Statut = e.Statut.ToString(), e.Fabricant, e.Modele, e.NumeroSerie,
            e.UniteCompteur, e.Compteur, e.FinGarantie, SousGarantie = e.FinGarantie != null && e.FinGarantie >= j,
            Parent = e.Parent == null ? null : e.Parent.Code,
            OrdresOuverts = db.OrdresTravail.Count(o => o.EquipementId == e.Id && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
                || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces)),
        }).ToListAsync();
    }

    public async Task<object> Equipement(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var e = await db.Equipements.AsNoTracking().Include(x => x.Famille).Include(x => x.Parent).Include(x => x.Fournisseur).Include(x => x.Responsable)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Équipement introuvable.");
        await DepotAutorise(e.DepotId);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var fin = DateTime.Today.AddDays(1);
        var debut = fin.AddMonths(-12);
        var arrets = await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == id && o.ArretDebut != null && o.Statut != StatutOrdreTravail.Annule
            && o.ArretDebut < fin && (o.ArretFin == null || o.ArretFin > debut)).Select(o => new ArretEquipement(o.ArretDebut!.Value, o.ArretFin, o.Defaillance)).ToListAsync();
        var debutVie = e.DateMiseEnService?.ToDateTime(TimeOnly.MinValue) ?? e.CreeLe;
        var kpiDebut = debutVie > debut ? debutVie : debut;
        var kpi = kpiDebut < fin ? GmaoCalculs.Indicateurs(arrets, kpiDebut, fin, p.GmaoHeuresParJour) : null;
        var couts = await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == id && (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture))
            .GroupBy(o => 1).Select(g => new { MainOeuvre = g.Sum(o => o.CoutMainOeuvre), Pieces = g.Sum(o => o.CoutPieces), Externe = g.Sum(o => o.CoutExterne), Total = g.Sum(o => o.CoutTotal) })
            .FirstOrDefaultAsync();
        string? facture = e.FactureAchatId == null ? null
            : await db.FacturesAchat.AsNoTracking().Where(f => f.Id == e.FactureAchatId).Select(f => f.Numero ?? f.NumeroFournisseur).FirstOrDefaultAsync();
        return new
        {
            Equipement = new
            {
                e.Id, e.Code, e.Designation, e.FamilleId, Famille = e.Famille?.Libelle, e.ParentId, Parent = e.Parent == null ? null : $"{e.Parent.Code} — {e.Parent.Designation}",
                e.DepotId, Depot = await db.Depots.Where(d => d.Id == e.DepotId).Select(d => d.Libelle).FirstOrDefaultAsync(),
                e.Localisation, Criticite = e.Criticite.ToString(), Statut = e.Statut.ToString(), e.Fabricant, e.Modele, e.NumeroSerie, e.AnneeFabrication,
                e.CaracteristiquesTechniques, e.DateAcquisition, e.FournisseurId, Fournisseur = e.Fournisseur?.RaisonSociale, e.FactureAchatId, Facture = facture,
                e.ReferenceAcquisition, e.CoutAcquisition, e.DateMiseEnService, e.FinGarantie, e.DureeVieAnnees, e.ValeurRemplacement,
                e.UniteCompteur, e.Compteur, e.CompteurLe, e.ResponsableId, Responsable = NomEmploye(e.Responsable), e.Notes,
                e.DateReforme, e.MotifReforme, e.ValeurCession, e.Version, e.CreeLe, e.CreePar, e.ModifieLe, e.ModifiePar,
            },
            Pieces = await db.PiecesRechangeEquipement.AsNoTracking().Where(x => x.EquipementId == id).OrderBy(x => x.Article!.Code)
                .Select(x => new { x.Id, x.ArticleId, x.Article!.Code, x.Article.Designation, x.Quantite, x.Notes,
                    Stock = db.Stocks.Where(s => s.ArticleId == x.ArticleId).Sum(s => (decimal?)s.Quantite) ?? 0 }).ToListAsync(),
            SousEnsembles = await db.Equipements.AsNoTracking().Where(x => x.ParentId == id).OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Designation, Statut = x.Statut.ToString() }).ToListAsync(),
            Plans = await db.PlansMaintenance.AsNoTracking().Where(x => x.EquipementId == id).OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Libelle, Type = x.Type.ToString(), Periodicite = x.Periodicite.ToString(), x.Intervalle, x.ProchaineDate, x.ProchainCompteur, x.DerniereDate, x.Actif }).ToListAsync(),
            Ordres = await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == id).OrderByDescending(o => o.Id).Take(100)
                .Select(o => new { o.Id, o.Numero, o.Titre, Type = o.Type.ToString(), Statut = o.Statut.ToString(), Priorite = o.Priorite.ToString(), o.DatePrevue, o.Fin, o.Defaillance,
                    HeuresArret = o.ArretDebut != null && o.ArretFin != null ? (decimal?)Math.Round((decimal)(o.ArretFin.Value - o.ArretDebut.Value).TotalHours, 2) : null,
                    Mode = db.CodesDefaillance.Where(c => c.Id == o.ModeDefaillanceId).Select(c => c.Libelle).FirstOrDefault(), o.CoutTotal }).ToListAsync(),
            Releves = await db.RelevesCompteur.AsNoTracking().Where(x => x.EquipementId == id).OrderByDescending(x => x.Date).Take(30)
                .Select(x => new { x.Id, x.Date, x.Valeur, x.Utilisateur, x.Notes, x.OrdreTravailId }).ToListAsync(),
            Demandes = await db.DemandesIntervention.AsNoTracking().Where(d => d.EquipementId == id).OrderByDescending(d => d.Id).Take(30)
                .Select(d => new { d.Id, d.Numero, d.Date, d.Description, Statut = d.Statut.ToString(), d.Demandeur, d.Automatique }).ToListAsync(),
            Indicateurs = kpi, Couts = couts,
        };
    }

    public async Task<object> EnregistrerEquipement(int? id, EquipementSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await DepotAutorise(s.DepotId);
        if (!await db.Depots.AnyAsync(d => d.Id == s.DepotId && !d.Virtuel)) throw new ErreurMetier("Choisissez le site (dépôt) de l'équipement.");
        Equipement e;
        if (id == null) e = new Equipement { CreePar = acces.Login };
        else
        {
            e = await EquipementModifiable(id.Value);
            Version(s.Version, e.Version);
            if (e.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Un équipement réformé n'est plus modifiable.");
        }
        e.Designation = Obligatoire(s.Designation, 200, "La désignation");
        if (s.ParentId != null)
        {
            if (s.ParentId == id) throw new ErreurMetier("Un équipement ne peut pas être son propre parent.");
            // Pas de boucle dans la hiérarchie
            var p = s.ParentId;
            for (var n = 0; p != null && n < 50; n++)
            {
                if (p == id) throw new ErreurMetier("Ce parent créerait une boucle dans la hiérarchie des équipements.");
                p = await db.Equipements.Where(x => x.Id == p).Select(x => x.ParentId).FirstOrDefaultAsync();
            }
        }
        if (s.FamilleId != null && !await db.FamillesEquipement.AnyAsync(f => f.Id == s.FamilleId)) throw new ErreurMetier("Famille introuvable.");
        if (s.FournisseurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.FournisseurId)) throw new ErreurMetier("Fournisseur introuvable.");
        if (s.FactureAchatId != null && !await db.FacturesAchat.AnyAsync(f => f.Id == s.FactureAchatId)) throw new ErreurMetier("Facture fournisseur introuvable.");
        if (s.ResponsableId != null && !await db.Employes.AnyAsync(x => x.Id == s.ResponsableId)) throw new ErreurMetier("Responsable introuvable.");
        if (s.AnneeFabrication is < 1900 or > 2200) throw new ErreurMetier("Année de fabrication invalide.");
        if (s.DateMiseEnService != null && s.DateAcquisition != null && s.DateMiseEnService < s.DateAcquisition)
            throw new ErreurMetier("La mise en service ne peut pas précéder l'acquisition.");
        Positif(s.CoutAcquisition, "Coût d'acquisition"); Positif(s.ValeurRemplacement, "Valeur de remplacement");
        e.FamilleId = s.FamilleId; e.ParentId = s.ParentId; e.DepotId = s.DepotId; e.Localisation = Texte(s.Localisation, 200, "La localisation");
        e.Criticite = s.Criticite; e.Fabricant = Texte(s.Fabricant, 120, "Le fabricant"); e.Modele = Texte(s.Modele, 120, "Le modèle");
        e.NumeroSerie = Texte(s.NumeroSerie, 120, "Le n° de série"); e.AnneeFabrication = s.AnneeFabrication;
        e.CaracteristiquesTechniques = Texte(s.CaracteristiquesTechniques, 4000, "Les caractéristiques");
        e.DateAcquisition = s.DateAcquisition; e.FournisseurId = s.FournisseurId; e.FactureAchatId = s.FactureAchatId;
        e.ReferenceAcquisition = Texte(s.ReferenceAcquisition, 120, "La référence d'acquisition"); e.CoutAcquisition = Montant.A3(s.CoutAcquisition);
        e.DateMiseEnService = s.DateMiseEnService; e.FinGarantie = s.FinGarantie; e.DureeVieAnnees = s.DureeVieAnnees;
        e.ValeurRemplacement = Montant.A3(s.ValeurRemplacement); e.UniteCompteur = Texte(s.UniteCompteur, 30, "L'unité du compteur");
        e.ResponsableId = s.ResponsableId; e.Notes = Texte(s.Notes, 4000, "Les notes");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id == null)
        {
            e.Code = await sequences.Code("EQP", s.Code, c => db.Equipements.AnyAsync(x => x.Code == c));
            if (s.CompteurInitial is { } ci) { Positif(ci, "Compteur initial"); e.Compteur = ci; e.CompteurLe = DateTime.UtcNow; }
            db.Equipements.Add(e);
        }
        else
        {
            var code = Texte(s.Code, 40, "Le code");
            if (code != null && code != e.Code)
            {
                if (await db.Equipements.AnyAsync(x => x.Code == code && x.Id != e.Id)) throw new ErreurMetier("Ce code d'équipement existe déjà.");
                e.Code = code;
            }
            e.Version++;
        }
        e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        if (s.Pieces != null)
        {
            var existantes = await db.PiecesRechangeEquipement.Where(x => x.EquipementId == e.Id).ToListAsync();
            db.PiecesRechangeEquipement.RemoveRange(existantes);
            foreach (var g in s.Pieces.Where(x => x.Quantite > 0).GroupBy(x => x.ArticleId))
            {
                if (!await db.Articles.AnyAsync(a => a.Id == g.Key)) throw new ErreurMetier("Pièce de rechange : article introuvable.");
                db.PiecesRechangeEquipement.Add(new PieceRechangeEquipement { EquipementId = e.Id, ArticleId = g.Key, Quantite = g.Sum(x => x.Quantite), Notes = Texte(g.First().Notes, 200, "La note") });
            }
            await db.SaveChangesAsync();
        }
        if (id == null && s.CompteurInitial is { } c0)
        {
            db.RelevesCompteur.Add(new ReleveCompteur { EquipementId = e.Id, Valeur = c0, Utilisateur = acces.Login, Notes = "Compteur initial" });
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return new { e.Id, e.Code, e.Version };
    }

    /// <summary>Mise à l'arrêt volontaire (stand-by) ou remise en service manuelle.</summary>
    public async Task<object> ChangerStatutEquipement(int id, StatutEquipementSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var e = await EquipementModifiable(id);
        Version(s.Version, e.Version);
        if (e.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Équipement réformé.");
        if (s.Statut is not (StatutEquipement.Arrete or StatutEquipement.EnService))
            throw new ErreurMetier("Seuls la mise à l'arrêt et la remise en service se font à la main ; pannes et maintenances suivent les demandes et ordres de travail.");
        e.Statut = s.Statut;
        if (s.Statut == StatutEquipement.EnService) await MajStatutEquipement(e.Id);
        e.Version++; e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        return new { e.Id, Statut = e.Statut.ToString(), e.Version };
    }

    /// <summary>Réforme (fin de vie, ISO 55000) : plans désactivés ; refusée tant qu'un ordre de travail est ouvert.</summary>
    public async Task<object> Reformer(int id, ReformeSaisie s)
    {
        await Autoriser(ActionDroit.Supprimer);
        var e = await EquipementModifiable(id);
        Version(s.Version, e.Version);
        if (e.Statut == StatutEquipement.Reforme) return new { e.Id, e.Version };
        if (await db.OrdresTravail.AnyAsync(o => o.EquipementId == id && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces || o.Statut == StatutOrdreTravail.Termine)))
            throw new ErreurMetier("Clôturez ou annulez d'abord les ordres de travail ouverts de cet équipement.");
        if (await db.Equipements.AnyAsync(x => x.ParentId == id && x.Statut != StatutEquipement.Reforme))
            throw new ErreurMetier("Réformez ou rattachez ailleurs ses sous-ensembles d'abord.");
        if (s.ValeurCession is { } v) Positif(v, "Valeur de cession");
        var motif = Obligatoire(s.Motif, 1000, "Le motif de réforme");
        await using var tx = await db.Database.BeginTransactionAsync();
        await ReformerInterne(e, s.Date, motif, s.ValeurCession);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { e.Id, e.Version };
    }

    /// <summary>
    /// Réforme sans contrôle de droit GMAO (appelée aussi par le parc automobile, dans sa transaction) : sortie de l'immobilisation liée,
    /// plans désactivés, demandes nouvelles annulées, véhicule lié réformé.
    /// </summary>
    public async Task ReformerInterne(Equipement e, DateOnly date, string motif, decimal? valeurCession, bool depuisParc = false, TypeSortie? typeSortie = null, int? acheteurId = null)
    {
        if (await db.OrdresTravail.AnyAsync(o => o.EquipementId == e.Id && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces || o.Statut == StatutOrdreTravail.Termine)))
            throw new ErreurMetier("Clôturez ou annulez d'abord les ordres de travail ouverts de cet équipement.");
        // Équipement immobilisé : la réforme entraîne la sortie de l'immobilisation (cession si une valeur est indiquée, sinon mise au rebut)
        await immobilisations.SortieDepuisReforme(e.Id, date, valeurCession, motif, typeSortie, acheteurId);
        e.Statut = StatutEquipement.Reforme; e.DateReforme = date; e.MotifReforme = motif;
        e.ValeurCession = valeurCession; e.Version++; e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
        foreach (var pl in await db.PlansMaintenance.Where(x => x.EquipementId == e.Id && x.Actif).ToListAsync()) { pl.Actif = false; pl.Version++; }
        foreach (var d in await db.DemandesIntervention.Where(x => x.EquipementId == e.Id && x.Statut == StatutDemandeIntervention.Nouvelle).ToListAsync())
        { d.Statut = StatutDemandeIntervention.Annulee; d.MotifRejet = "Équipement réformé"; d.TraiteeLe = DateTime.UtcNow; d.TraiteePar = acces.Login; }
        // Véhicule du parc réformé depuis la GMAO : le parc suit (affectation close, cartes carburant désactivées)
        if (!depuisParc && await db.Vehicules.FirstOrDefaultAsync(x => x.EquipementId == e.Id) is { Statut: StatutVehicule.EnService } v)
        {
            v.Statut = StatutVehicule.Reforme; v.DateReforme = date; v.MotifReforme = motif; v.PrixCession = valeurCession; v.KmReforme = e.Compteur;
            v.TypeReforme = valeurCession is > 0 ? TypeReformeVehicule.Cession : TypeReformeVehicule.Epave; v.Version++;
            foreach (var a in await db.AffectationsVehicule.Where(x => x.VehiculeId == v.Id && x.Fin == null).ToListAsync())
            { a.Fin = date.ToDateTime(TimeOnly.MinValue); a.KmFin = e.Compteur; }
            foreach (var c in await db.CartesCarburant.Where(x => x.VehiculeId == v.Id && x.Active).ToListAsync()) c.Active = false;
            db.EvenementsVehicule.Add(new EvenementVehicule { VehiculeId = v.Id, Date = DateTime.UtcNow, Type = TypeEvenementVehicule.Reforme, Libelle = $"Réformé depuis la GMAO : {motif}", Kilometrage = e.Compteur, Utilisateur = acces.Login });
        }
    }

    /// <summary>Relevé de compteur sans contrôle de droit GMAO (kilométrage saisi au parc automobile : pleins, affectations, retours).</summary>
    public Task ReleveInterne(Equipement e, decimal valeur, DateTime? date, string? notes) => EnregistrerReleve(e, valeur, date, notes, null);

    public async Task<object> Releve(int id, ReleveSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var e = await EquipementModifiable(id);
        await EnregistrerReleve(e, s.Valeur, s.Date, Texte(s.Notes, 500, "La note"), null);
        await db.SaveChangesAsync();
        return new { e.Id, e.Compteur, e.Version };
    }

    async Task EnregistrerReleve(Equipement e, decimal valeur, DateTime? date, string? notes, int? ordreId)
    {
        if (string.IsNullOrEmpty(e.UniteCompteur)) throw new ErreurMetier("Cet équipement n'a pas de compteur (renseignez son unité : heures, km, cycles…).");
        Positif(valeur, "Valeur du compteur");
        if (valeur < e.Compteur) throw new ErreurMetier($"Le compteur ne peut pas diminuer (dernière valeur : {e.Compteur:0.##} {e.UniteCompteur}).");
        var d = date ?? DateTime.UtcNow;
        if (d > DateTime.UtcNow.AddMinutes(5)) throw new ErreurMetier("Le relevé ne peut pas être daté dans le futur.");
        e.Compteur = valeur; e.CompteurLe = d; e.Version++; e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
        db.RelevesCompteur.Add(new ReleveCompteur { EquipementId = e.Id, Date = d, Valeur = valeur, Notes = notes, OrdreTravailId = ordreId, Utilisateur = acces.Login });
    }

    // ───────────── Référentiels ─────────────

    public async Task<object> EnregistrerFamille(int? id, FamilleEquipementSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var code = Obligatoire(s.Code, 30, "Le code").ToUpperInvariant();
        if (await db.FamillesEquipement.AnyAsync(f => f.Code == code && f.Id != (id ?? 0))) throw new ErreurMetier("Ce code de famille existe déjà.");
        var f = id == null ? new FamilleEquipement() : await db.FamillesEquipement.FindAsync(id.Value) ?? throw new ErreurMetier("Famille introuvable.");
        f.Code = code; f.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); f.Description = Texte(s.Description, 1000, "La description"); f.Actif = s.Actif;
        if (id == null) db.FamillesEquipement.Add(f);
        await db.SaveChangesAsync();
        return new { f.Id };
    }

    public async Task<object> EnregistrerCode(int? id, CodeDefaillanceSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var code = Obligatoire(s.Code, 20, "Le code").ToUpperInvariant();
        if (await db.CodesDefaillance.AnyAsync(c => c.Type == s.Type && c.Code == code && c.Id != (id ?? 0))) throw new ErreurMetier("Ce code existe déjà pour ce type.");
        var c = id == null ? new CodeDefaillance() : await db.CodesDefaillance.FindAsync(id.Value) ?? throw new ErreurMetier("Code introuvable.");
        if (id != null && c.Type != s.Type && await db.OrdresTravail.AnyAsync(o => o.ModeDefaillanceId == id || o.CauseDefaillanceId == id || o.MecanismeDefaillanceId == id || o.ActionId == id))
            throw new ErreurMetier("Ce code est utilisé : son type ne peut plus changer (désactivez-le et créez-en un autre).");
        c.Type = s.Type; c.Code = code; c.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); c.Actif = s.Actif;
        if (id == null) db.CodesDefaillance.Add(c);
        await db.SaveChangesAsync();
        return new { c.Id };
    }

    // ───────────── Plans de maintenance préventive ─────────────

    public async Task<object> Plans(int? equipementId, bool? actif, bool echus = false)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await acces.Depots();
        var r = db.PlansMaintenance.AsNoTracking().Include(x => x.Equipement).Where(x => ids == null || ids.Contains(x.Equipement!.DepotId));
        if (equipementId != null) r = r.Where(x => x.EquipementId == equipementId);
        if (actif != null) r = r.Where(x => x.Actif == actif);
        var liste = await r.OrderBy(x => x.ProchaineDate).ThenBy(x => x.Code).ToListAsync();
        var ouverts = await db.OrdresTravail.AsNoTracking().Where(o => o.PlanId != null && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces)).Select(o => new { PlanId = o.PlanId!.Value, o.Id, o.Numero }).ToListAsync();
        var j = AujourdHui;
        var res = liste.Select(x =>
        {
            var ot = ouverts.FirstOrDefault(o => o.PlanId == x.Id);
            return new
            {
                x.Id, x.Code, x.Libelle, x.EquipementId, Equipement = $"{x.Equipement!.Code} — {x.Equipement.Designation}", x.Equipement.UniteCompteur, CompteurActuel = x.Equipement.Compteur,
                Type = x.Type.ToString(), Periodicite = x.Periodicite.ToString(), x.Intervalle, x.DerniereDate, x.ProchaineDate, x.ProchainCompteur,
                x.DureeEstimeeHeures, Priorite = x.Priorite.ToString(), x.Actif,
                EnRetard = GmaoCalculs.EnRetard(x, j, x.Equipement.Compteur), AGenerer = ot == null && GmaoCalculs.AGenerer(x, j, x.Equipement.Compteur),
                OrdreOuvertId = ot?.Id, OrdreOuvert = ot?.Numero,
            };
        });
        return echus ? res.Where(x => x.EnRetard || x.AGenerer).ToList() : res.ToList();
    }

    public async Task<object> Plan(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var x = await db.PlansMaintenance.AsNoTracking().Include(p => p.Equipement).Include(p => p.Taches).Include(p => p.Pieces).ThenInclude(p => p.Article)
            .FirstOrDefaultAsync(p => p.Id == id) ?? throw new ErreurMetier("Plan introuvable.");
        await DepotAutorise(x.Equipement!.DepotId);
        return new
        {
            x.Id, x.Code, x.Libelle, x.EquipementId, Equipement = $"{x.Equipement.Code} — {x.Equipement.Designation}", x.Equipement.UniteCompteur,
            Type = x.Type.ToString(), Periodicite = x.Periodicite.ToString(), x.Intervalle, x.DerniereDate, x.DernierCompteur, x.ProchaineDate, x.ProchainCompteur,
            x.Anticipation, x.DureeEstimeeHeures, Priorite = x.Priorite.ToString(), x.TechnicienId, x.Instructions, x.Actif, x.Version,
            Taches = x.Taches.OrderBy(t => t.Ordre).Select(t => new { t.Libelle, t.ValeurAttendue, t.Obligatoire }),
            Pieces = x.Pieces.Select(p => new { p.ArticleId, p.Article!.Code, p.Article.Designation, p.Quantite }),
            Historique = await db.OrdresTravail.AsNoTracking().Where(o => o.PlanId == id).OrderByDescending(o => o.Id).Take(20)
                .Select(o => new { o.Id, o.Numero, Statut = o.Statut.ToString(), o.DatePrevue, o.Echeance, o.Fin }).ToListAsync(),
        };
    }

    public async Task<object> EnregistrerPlan(int? id, PlanSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var eq = await EquipementModifiable(s.EquipementId);
        if (eq.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Équipement réformé : pas de nouveau plan.");
        if (!GmaoCalculs.EstPreventif(s.Type) && s.Type != TypeMaintenance.Ameliorative)
            throw new ErreurMetier("Un plan porte sur de la maintenance préventive (systématique, conditionnelle) ou réglementaire.");
        if (s.Intervalle <= 0 || s.Intervalle > 1_000_000) throw new ErreurMetier("L'intervalle doit être positif.");
        if (s.Periodicite != PeriodiciteMaintenance.Compteur && s.Intervalle != Math.Round(s.Intervalle)) throw new ErreurMetier("Un intervalle calendaire est un nombre entier.");
        if (s.Periodicite == PeriodiciteMaintenance.Compteur && string.IsNullOrEmpty(eq.UniteCompteur))
            throw new ErreurMetier("Plan au compteur : renseignez d'abord l'unité du compteur de l'équipement (heures, km, cycles…).");
        Positif(s.Anticipation, "Anticipation"); Positif(s.DureeEstimeeHeures, "Durée estimée");
        if (s.TechnicienId != null && !await db.Employes.AnyAsync(e => e.Id == s.TechnicienId)) throw new ErreurMetier("Technicien introuvable.");
        PlanMaintenance p;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id == null) p = new PlanMaintenance();
        else
        {
            p = await db.PlansMaintenance.Include(x => x.Taches).Include(x => x.Pieces).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Plan introuvable.");
            Version(s.Version, p.Version);
            await DepotAutorise((await db.Equipements.FirstAsync(e => e.Id == p.EquipementId)).DepotId);
        }
        var changementRythme = id == null || p.Periodicite != s.Periodicite || p.Intervalle != s.Intervalle;
        p.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); p.EquipementId = s.EquipementId; p.Type = s.Type; p.Periodicite = s.Periodicite;
        p.Intervalle = s.Intervalle; p.Anticipation = s.Anticipation; p.DureeEstimeeHeures = s.DureeEstimeeHeures; p.Priorite = s.Priorite;
        p.TechnicienId = s.TechnicienId; p.Instructions = Texte(s.Instructions, 4000, "Les instructions"); p.Actif = s.Actif;
        // Première échéance : saisie, sinon un intervalle après la mise en service (ou aujourd'hui) ; au compteur, depuis la valeur actuelle
        if (s.Periodicite == PeriodiciteMaintenance.Compteur)
        {
            p.ProchaineDate = null;
            p.ProchainCompteur = s.ProchainCompteur ?? (changementRythme || p.ProchainCompteur == null ? (p.DernierCompteur ?? eq.Compteur) + s.Intervalle : p.ProchainCompteur);
        }
        else
        {
            p.ProchainCompteur = null;
            p.ProchaineDate = s.ProchaineDate ?? (changementRythme || p.ProchaineDate == null
                ? GmaoCalculs.Ajouter(p.DerniereDate ?? eq.DateMiseEnService ?? AujourdHui, s.Periodicite, s.Intervalle) : p.ProchaineDate);
        }
        if (s.Taches != null)
        {
            p.Taches.Clear();
            var n = 0;
            foreach (var t in s.Taches.Where(t => !string.IsNullOrWhiteSpace(t.Libelle)))
                p.Taches.Add(new TachePlanMaintenance { Ordre = ++n, Libelle = Obligatoire(t.Libelle, 300, "Une tâche"), ValeurAttendue = Texte(t.ValeurAttendue, 100, "La valeur attendue"), Obligatoire = t.Obligatoire });
        }
        if (s.Pieces != null)
        {
            p.Pieces.Clear();
            foreach (var g in s.Pieces.Where(x => x.Quantite > 0).GroupBy(x => x.ArticleId))
            {
                if (!await db.Articles.AnyAsync(a => a.Id == g.Key && a.GereStock)) throw new ErreurMetier("Pièce prévue : article introuvable ou non géré en stock.");
                p.Pieces.Add(new PiecePlanMaintenance { ArticleId = g.Key, Quantite = g.Sum(x => x.Quantite) });
            }
        }
        p.ModifieLe = DateTime.UtcNow; p.ModifiePar = acces.Login;
        if (id == null)
        {
            p.Code = await sequences.Code("PMP", s.Code, c => db.PlansMaintenance.AnyAsync(x => x.Code == c));
            db.PlansMaintenance.Add(p);
        }
        else p.Version++;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { p.Id, p.Code, p.Version };
    }

    public async Task<object> SupprimerPlan(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var p = await db.PlansMaintenance.Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Plan introuvable.");
        await DepotAutorise(p.Equipement!.DepotId);
        if (await db.OrdresTravail.AnyAsync(o => o.PlanId == id))
        {
            // Historique conservé : le plan est seulement désactivé
            p.Actif = false; p.Version++;
            await db.SaveChangesAsync();
            return new { p.Id, Desactive = true };
        }
        db.PlansMaintenance.Remove(p);
        await db.SaveChangesAsync();
        return new { p.Id, Supprime = true };
    }

    /// <summary>
    /// Génère les ordres de travail des plans arrivés à échéance (anticipation comprise) : un seul ordre ouvert par plan.
    /// Les tâches et pièces prévues du plan sont recopiées. Peut être lancé à la main ou chaque jour.
    /// </summary>
    public async Task<object> GenererOrdres(int? planId = null)
    {
        await Autoriser(ActionDroit.Creer);
        var ids = await acces.Depots();
        var plans = await db.PlansMaintenance.Include(x => x.Equipement).Include(x => x.Taches).Include(x => x.Pieces)
            .Where(x => x.Actif && (planId == null || x.Id == planId) && x.Equipement!.Statut != StatutEquipement.Reforme
                && (ids == null || ids.Contains(x.Equipement.DepotId))).ToListAsync();
        var ouverts = await db.OrdresTravail.Where(o => o.PlanId != null && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces)).Select(o => o.PlanId!.Value).ToListAsync();
        var crees = new List<string>();
        var j = AujourdHui;
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var p in plans.Where(p => !ouverts.Contains(p.Id) && (planId != null || GmaoCalculs.AGenerer(p, j, p.Equipement!.Compteur))))
        {
            var prevue = p.ProchaineDate is { } d ? (d < j ? j : d) : j;
            var ot = new OrdreTravail
            {
                Numero = await sequences.Suivant("OTM", j), Titre = p.Libelle, Type = p.Type, Priorite = p.Priorite, Statut = StatutOrdreTravail.Planifie,
                EquipementId = p.EquipementId, PlanId = p.Id, Description = p.Instructions, DatePrevue = prevue, Echeance = p.ProchaineDate,
                CompteurEcheance = p.ProchainCompteur, DureeEstimeeHeures = p.DureeEstimeeHeures, TechnicienId = p.TechnicienId,
                CreePar = acces.Login ?? "planification", ModifiePar = acces.Login,
            };
            foreach (var t in p.Taches.OrderBy(t => t.Ordre))
                ot.Taches.Add(new TacheOrdreTravail { Ordre = t.Ordre, Libelle = t.Libelle, ValeurAttendue = t.ValeurAttendue, Obligatoire = t.Obligatoire });
            foreach (var pc in p.Pieces)
                ot.Pieces.Add(new PieceOrdreTravail { ArticleId = pc.ArticleId, Quantite = pc.Quantite, DepotId = p.Equipement!.DepotId, Statut = StatutPieceMaintenance.Prevue });
            db.OrdresTravail.Add(ot);
            crees.Add(ot.Numero);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Crees = crees.Count, Numeros = crees };
    }

    // ───────────── Demandes d'intervention ─────────────

    public async Task<object> Demandes(StatutDemandeIntervention? statut, int? equipementId, bool? aValider = null)
    {
        await Autoriser(ActionDroit.Lire, Modules.GmaoDemandes);
        var ids = await acces.Depots();
        var moi = acces.Login;
        var r = db.DemandesIntervention.AsNoTracking().Where(d => ids == null || ids.Contains(d.Equipement!.DepotId));
        if (statut != null) r = r.Where(d => d.Statut == statut);
        if (aValider == true) r = r.Where(d => !d.Automatique && d.Demandeur == moi
            && db.OrdresTravail.Any(o => o.Id == d.OrdreTravailId && o.Statut == StatutOrdreTravail.Termine && o.ValideLe == null));
        if (equipementId != null) r = r.Where(d => d.EquipementId == equipementId);
        return await r.OrderBy(d => d.Statut).ThenBy(d => d.Priorite).ThenByDescending(d => d.Date).Take(500).Select(d => new
        {
            d.Id, d.Numero, d.Date, d.EquipementId, Equipement = d.Equipement!.Code + " — " + d.Equipement.Designation, d.Equipement.Localisation,
            d.Description, Priorite = d.Priorite.ToString(), d.EquipementArrete, Statut = d.Statut.ToString(), d.Demandeur,
            d.OrdreTravailId, Ordre = db.OrdresTravail.Where(o => o.Id == d.OrdreTravailId).Select(o => o.Numero).FirstOrDefault(),
            OrdreStatut = db.OrdresTravail.Where(o => o.Id == d.OrdreTravailId).Select(o => o.Statut.ToString()).FirstOrDefault(),
            d.TraiteePar, d.TraiteeLe, d.MotifRejet, d.Automatique,
            Reception = db.OrdresTravail.Where(o => o.Id == d.OrdreTravailId).Select(o => new
            {
                o.Fin, o.TravauxRealises, o.ValideLe, o.ValidePar, o.Satisfaction, o.AvisDemandeur, o.RefusDemandeur, o.RefuseLe, o.MotifRefusDemandeur,
                AValider = !d.Automatique && d.Demandeur == moi && o.Statut == StatutOrdreTravail.Termine && o.ValideLe == null,
            }).FirstOrDefault(),
        }).ToListAsync();
    }

    public async Task<object> CreerDemande(DemandeInterventionSaisie s)
    {
        await Autoriser(ActionDroit.Creer, Modules.GmaoDemandes);
        var e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == s.EquipementId) ?? throw new ErreurMetier("Équipement introuvable.");
        await DepotAutorise(e.DepotId);
        if (e.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Cet équipement est réformé.");
        var date = s.Date ?? DateTime.UtcNow;
        if (date > DateTime.UtcNow.AddMinutes(5)) throw new ErreurMetier("La demande ne peut pas être datée dans le futur.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = new DemandeIntervention
        {
            Numero = await sequences.Suivant("DIN", DateOnly.FromDateTime(date)), Date = date, EquipementId = e.Id,
            Description = Obligatoire(s.Description, 2000, "La description de l'anomalie"), Priorite = s.Priorite, EquipementArrete = s.EquipementArrete,
            Demandeur = acces.Login,
        };
        db.DemandesIntervention.Add(d);
        if (s.EquipementArrete && e.Statut == StatutEquipement.EnService) e.Statut = StatutEquipement.EnPanne;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { d.Id, d.Numero };
    }

    /// <summary>Acceptation (création d'un ordre correctif, arrêt chronométré depuis la demande) ou rejet motivé.</summary>
    public async Task<object> DeciderDemande(int id, DecisionDemandeSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, Modules.GmaoDemandes);
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await db.DemandesIntervention.Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await DepotAutorise(d.Equipement!.DepotId);
        if (d.Statut != StatutDemandeIntervention.Nouvelle) throw new ErreurMetier("Cette demande a déjà été traitée.");
        d.TraiteeLe = DateTime.UtcNow; d.TraiteePar = acces.Login;
        if (!s.Accepter)
        {
            d.Statut = StatutDemandeIntervention.Rejetee; d.MotifRejet = Obligatoire(s.Motif, 1000, "Le motif du rejet");
            await db.SaveChangesAsync();
            await MajStatutEquipement(d.EquipementId);
            await db.SaveChangesAsync(); await tx.CommitAsync();
            return new { d.Id, Statut = d.Statut.ToString() };
        }
        if (s.TechnicienId != null && !await db.Employes.AnyAsync(e => e.Id == s.TechnicienId)) throw new ErreurMetier("Technicien introuvable.");
        var ot = new OrdreTravail
        {
            Numero = await sequences.Suivant("OTM", AujourdHui), Titre = d.Description.Length > 120 ? d.Description[..117] + "…" : d.Description,
            Type = s.Type, Priorite = d.Priorite, Statut = StatutOrdreTravail.Planifie, EquipementId = d.EquipementId, DemandeId = d.Id,
            Description = d.Description, DatePrevue = s.DatePrevue ?? AujourdHui, DureeEstimeeHeures = 1, TechnicienId = s.TechnicienId,
            Defaillance = GmaoCalculs.EstCorrectif(s.Type), ArretDebut = d.EquipementArrete ? d.Date : null, CreePar = acces.Login, ModifiePar = acces.Login,
            ModeDefaillanceId = d.ModeDefaillanceId,
        };
        db.OrdresTravail.Add(ot);
        await db.SaveChangesAsync();
        d.Statut = StatutDemandeIntervention.Acceptee; d.OrdreTravailId = ot.Id;
        await db.SaveChangesAsync();
        await MajStatutEquipement(d.EquipementId);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { d.Id, Statut = d.Statut.ToString(), OrdreId = ot.Id, ot.Numero };
    }

    /// <summary>
    /// Réception des travaux par le demandeur (utilisateur final) sur un ordre terminé : il valide (satisfaction, avis), ce qui permet
    /// la clôture par le responsable maintenance, ou refuse avec un motif, ce qui rouvre l'ordre pour reprise.
    /// </summary>
    public async Task<object> ValiderTravaux(int demandeId, ValidationTravauxSaisie s)
    {
        await Autoriser(ActionDroit.Lire, Modules.GmaoDemandes);
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await db.DemandesIntervention.Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == demandeId) ?? throw new ErreurMetier("Demande introuvable.");
        await DepotAutorise(d.Equipement!.DepotId);
        if (!GmaoCalculs.ValidationRequise(d.Demandeur, d.Automatique)) throw new ErreurMetier("Cette demande n'appelle pas de validation des travaux.");
        if (!string.Equals(d.Demandeur, acces.Login, StringComparison.OrdinalIgnoreCase))
            throw new ErreurMetier($"Seul le demandeur ({d.Demandeur}) valide les travaux de sa demande.");
        var o = d.OrdreTravailId == null ? null : await Ordre(d.OrdreTravailId.Value);
        if (o == null || o.Statut != StatutOrdreTravail.Termine) throw new ErreurMetier("Les travaux ne sont pas terminés : rien à valider pour l'instant.");
        if (o.ValideLe != null) throw new ErreurMetier("Les travaux sont déjà validés.");
        var maintenant = DateTime.UtcNow;
        if (s.Accepter)
        {
            if (s.Satisfaction is < 1 or > 5) throw new ErreurMetier("La satisfaction se note de 1 à 5.");
            o.ValideLe = maintenant; o.ValidePar = acces.Login; o.Satisfaction = s.Satisfaction; o.AvisDemandeur = Texte(s.Commentaire, 1000, "L'avis");
        }
        else
        {
            o.MotifRefusDemandeur = Obligatoire(s.Commentaire, 1000, "Le motif du refus");
            o.RefusDemandeur++; o.RefuseLe = maintenant;
            o.Statut = StatutOrdreTravail.EnCours; o.Fin = null;
        }
        Toucher(o);
        await db.SaveChangesAsync();
        await MajStatutEquipement(o.EquipementId);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, o.Numero, Statut = o.Statut.ToString(), o.Version };
    }

    // ───────────── Ordres de travail ─────────────

    public async Task<object> Ordres(StatutOrdreTravail? statut, bool? ouverts, int? equipementId, int? technicienId, TypeMaintenance? type,
        DateOnly? du, DateOnly? au, string? q, int page = 1, int taille = 100)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await acces.Depots();
        var r = db.OrdresTravail.AsNoTracking().Where(o => ids == null || ids.Contains(o.Equipement!.DepotId));
        if (statut != null) r = r.Where(o => o.Statut == statut);
        if (ouverts == true) r = r.Where(o => o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
            || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces);
        if (equipementId != null) r = r.Where(o => o.EquipementId == equipementId);
        if (technicienId != null) r = r.Where(o => o.TechnicienId == technicienId || o.MainOeuvre.Any(m => m.EmployeId == technicienId));
        if (type != null) r = r.Where(o => o.Type == type);
        if (du != null) r = r.Where(o => o.DatePrevue >= du);
        if (au != null) r = r.Where(o => o.DatePrevue <= au);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            r = r.Where(o => o.Numero.ToLower().Contains(t) || o.Titre.ToLower().Contains(t) || o.Equipement!.Code.ToLower().Contains(t) || o.Equipement.Designation.ToLower().Contains(t));
        }
        var total = await r.CountAsync();
        taille = Math.Clamp(taille, 1, 500);
        var j = AujourdHui;
        var items = await r.OrderBy(o => o.Statut == StatutOrdreTravail.Cloture || o.Statut == StatutOrdreTravail.Annule)
            .ThenBy(o => o.Priorite).ThenBy(o => o.DatePrevue).ThenByDescending(o => o.Id)
            .Skip((Math.Max(1, page) - 1) * taille).Take(taille).Select(o => new
            {
                o.Id, o.Numero, o.Titre, Type = o.Type.ToString(), Priorite = o.Priorite.ToString(), Statut = o.Statut.ToString(),
                o.EquipementId, Equipement = o.Equipement!.Code + " — " + o.Equipement.Designation, o.DatePrevue, o.DureeEstimeeHeures,
                Technicien = o.Technicien == null ? null : o.Technicien.Prenom + " " + o.Technicien.Nom, o.Debut, o.Fin, o.CoutTotal, o.Defaillance,
                EnRetard = o.DatePrevue < j && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
                    || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces),
                Plan = o.Plan == null ? null : o.Plan.Code,
            }).ToListAsync();
        return new { total, items };
    }

    public async Task<object> OrdreDetail(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var o = await db.OrdresTravail.AsNoTracking().Include(x => x.Equipement).Include(x => x.Technicien).Include(x => x.Plan)
            .Include(x => x.Taches).Include(x => x.MainOeuvre).ThenInclude(m => m.Employe)
            .Include(x => x.Pieces).ThenInclude(p => p.Article).Include(x => x.CoutsExternes).ThenInclude(c => c.Fournisseur)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ordre de travail introuvable.");
        await DepotAutorise(o.Equipement!.DepotId);
        var codes = await db.CodesDefaillance.AsNoTracking().Where(c => c.Id == o.ModeDefaillanceId || c.Id == o.CauseDefaillanceId || c.Id == o.MecanismeDefaillanceId || c.Id == o.ActionId)
            .ToDictionaryAsync(c => c.Id, c => $"{c.Code} — {c.Libelle}");
        string? C(int? x) => x != null && codes.TryGetValue(x.Value, out var l) ? l : null;
        var demande = o.DemandeId == null ? null : await db.DemandesIntervention.AsNoTracking().Where(d => d.Id == o.DemandeId)
            .Select(d => new { d.Id, d.Numero, d.Date, d.Demandeur, d.Description, d.Automatique }).FirstOrDefaultAsync();
        var depots = await db.Depots.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Libelle);
        var tacite = (await db.Parametres.AsNoTracking().FirstAsync()).GmaoValidationTaciteJours;
        var requise = demande != null && GmaoCalculs.ValidationRequise(demande.Demandeur, demande.Automatique);
        var reception = new
        {
            Requise = requise, Demandeur = requise ? demande!.Demandeur : null, o.ValideLe, o.ValidePar, o.Satisfaction, o.AvisDemandeur,
            o.RefusDemandeur, o.RefuseLe, o.MotifRefusDemandeur,
            TaciteLe = requise && o.ValideLe == null && o.Statut == StatutOrdreTravail.Termine ? GmaoCalculs.ValidationTacite(o.Fin, tacite) : null,
            Acquise = GmaoCalculs.ValidationAcquise(requise, o.ValideLe, o.Fin, tacite, DateTime.UtcNow),
            PeutCloturer = await droits.Peut(Modules.GmaoCloture, ActionDroit.Modifier),
        };
        return new
        {
            o.Id, o.Numero, o.Titre, Type = o.Type.ToString(), Priorite = o.Priorite.ToString(), Statut = o.Statut.ToString(), o.EquipementId,
            Equipement = new { o.Equipement.Id, o.Equipement.Code, o.Equipement.Designation, o.Equipement.Localisation, o.Equipement.DepotId,
                Depot = depots.GetValueOrDefault(o.Equipement.DepotId), o.Equipement.UniteCompteur, o.Equipement.Compteur, Statut = o.Equipement.Statut.ToString(),
                Criticite = o.Equipement.Criticite.ToString(), o.Equipement.Fabricant, o.Equipement.Modele, o.Equipement.NumeroSerie },
            o.PlanId, Plan = o.Plan == null ? null : $"{o.Plan.Code} — {o.Plan.Libelle}", Demande = demande,
            o.Description, o.DatePrevue, o.Echeance, o.CompteurEcheance, o.DureeEstimeeHeures, o.TechnicienId, Technicien = NomEmploye(o.Technicien),
            o.Debut, o.Fin, o.ArretDebut, o.ArretFin,
            HeuresArret = o.ArretDebut != null ? (decimal?)Math.Round((decimal)((o.ArretFin ?? DateTime.UtcNow) - o.ArretDebut.Value).TotalHours, 2) : null,
            o.Defaillance, o.ModeDefaillanceId, o.CauseDefaillanceId, o.MecanismeDefaillanceId, o.ActionId,
            Mode = C(o.ModeDefaillanceId), Cause = C(o.CauseDefaillanceId), Mecanisme = C(o.MecanismeDefaillanceId), Action = C(o.ActionId),
            o.Diagnostic, o.TravauxRealises, o.CompteurReleve, o.CoutMainOeuvre, o.CoutPieces, o.CoutExterne, o.CoutTotal, o.Notes, o.Version,
            o.CreeLe, o.CreePar, o.ModifieLe, o.ModifiePar, o.ClotureLe, o.CloturePar, o.MotifAnnulation, Reception = reception,
            Taches = o.Taches.OrderBy(t => t.Ordre).Select(t => new { t.Id, t.Ordre, t.Libelle, t.ValeurAttendue, t.Obligatoire, t.Faite, t.Resultat, t.NonConforme, t.FaiteLe, t.FaitePar }),
            MainOeuvre = o.MainOeuvre.OrderBy(m => m.Date).ThenBy(m => m.Id).Select(m => new { m.Id, m.EmployeId, m.Intervenant, m.Date, m.Heures, m.TauxHoraire, m.Montant }),
            Pieces = o.Pieces.OrderBy(p => p.Id).Select(p => new { p.Id, p.ArticleId, p.Article!.Code, p.Article.Designation, Suivi = p.Article.Suivi.ToString(), p.DepotId,
                Depot = depots.GetValueOrDefault(p.DepotId), p.Quantite, p.LotStockId, p.ZoneId, p.NumerosSerie, Statut = p.Statut.ToString(), p.CoutUnitaire, p.CoutTotal, p.ConsommeeLe }),
            CoutsExternes = o.CoutsExternes.OrderBy(c => c.Date).Select(c => new { c.Id, c.FournisseurId, Fournisseur = c.Fournisseur == null ? null : c.Fournisseur.RaisonSociale, c.Libelle, c.Reference, c.MontantHt, c.Date }),
        };
    }

    public async Task<object> EnregistrerOrdre(int? id, OrdreTravailSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var eq = await EquipementModifiable(s.EquipementId);
        if (eq.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Équipement réformé.");
        if (s.TechnicienId != null && !await db.Employes.AnyAsync(e => e.Id == s.TechnicienId)) throw new ErreurMetier("Technicien introuvable.");
        Positif(s.DureeEstimeeHeures, "Durée estimée");
        if (s.ArretDebut > DateTime.UtcNow.AddMinutes(5)) throw new ErreurMetier("Le début d'arrêt ne peut pas être dans le futur.");
        await using var tx = await db.Database.BeginTransactionAsync();
        OrdreTravail o;
        if (id == null)
        {
            o = new OrdreTravail { Numero = await sequences.Suivant("OTM", AujourdHui), Statut = StatutOrdreTravail.Planifie, CreePar = acces.Login };
            db.OrdresTravail.Add(o);
        }
        else
        {
            o = await Ordre(id.Value);
            Ouvert(o); Version(s.Version, o.Version);
            if (o.EquipementId != s.EquipementId && (o.Pieces.Any(p => p.Statut == StatutPieceMaintenance.Consommee) || o.MainOeuvre.Count > 0))
                throw new ErreurMetier("Des temps ou des pièces sont déjà saisis : l'équipement ne peut plus changer.");
            o.Version++;
        }
        o.Titre = Obligatoire(s.Titre, 200, "Le titre"); o.Type = s.Type; o.Priorite = s.Priorite; o.EquipementId = s.EquipementId;
        o.DatePrevue = s.DatePrevue; o.DureeEstimeeHeures = s.DureeEstimeeHeures; o.TechnicienId = s.TechnicienId;
        o.Description = Texte(s.Description, 4000, "La description"); o.Notes = Texte(s.Notes, 4000, "Les notes");
        o.Defaillance = s.Defaillance && GmaoCalculs.EstCorrectif(s.Type);
        if (s.ArretDebut != null) o.ArretDebut = s.ArretDebut;
        if (s.Taches != null && o.Taches.All(t => !t.Faite))
        {
            o.Taches.Clear();
            var n = 0;
            foreach (var t in s.Taches.Where(t => !string.IsNullOrWhiteSpace(t.Libelle)))
                o.Taches.Add(new TacheOrdreTravail { Ordre = ++n, Libelle = Obligatoire(t.Libelle, 300, "Une tâche"), ValeurAttendue = Texte(t.ValeurAttendue, 100, "La valeur attendue"), Obligatoire = t.Obligatoire });
        }
        o.ModifieLe = DateTime.UtcNow; o.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await MajStatutEquipement(o.EquipementId);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { o.Id, o.Numero, o.Version };
    }

    /// <summary>Saisie de la réalisation : dates, arrêt, diagnostic codifié (ISO 14224), travaux, compteur.</summary>
    public async Task<object> Realisation(int id, RealisationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Ordre(id);
        if (o.Statut is StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule) throw new ErreurMetier("Ordre clôturé ou annulé.");
        Version(s.Version, o.Version);
        var maintenant = DateTime.UtcNow.AddMinutes(5);
        foreach (var (v, nom) in new[] { (s.Debut, "Le début"), (s.Fin, "La fin"), (s.ArretDebut, "Le début d'arrêt"), (s.ArretFin, "La fin d'arrêt") })
            if (v > maintenant) throw new ErreurMetier($"{nom} ne peut pas être dans le futur.");
        if (s.Debut != null && s.Fin != null && s.Fin < s.Debut) throw new ErreurMetier("La fin de l'intervention doit suivre son début.");
        if (s.ArretDebut != null && s.ArretFin != null && s.ArretFin < s.ArretDebut) throw new ErreurMetier("La fin d'arrêt doit suivre son début.");
        if (s.ArretFin != null && s.ArretDebut == null && o.ArretDebut == null) throw new ErreurMetier("Indiquez le début de l'arrêt.");
        foreach (var (cid, type) in new[] { (s.ModeDefaillanceId, TypeCodeDefaillance.Mode), (s.CauseDefaillanceId, TypeCodeDefaillance.Cause),
            (s.MecanismeDefaillanceId, TypeCodeDefaillance.Mecanisme), (s.ActionId, TypeCodeDefaillance.Action) })
            if (cid != null && !await db.CodesDefaillance.AnyAsync(c => c.Id == cid && c.Type == type)) throw new ErreurMetier("Code de défaillance invalide.");
        o.Debut = s.Debut; o.Fin = s.Fin; o.ArretDebut = s.ArretDebut; o.ArretFin = s.ArretFin;
        o.Defaillance = s.Defaillance && GmaoCalculs.EstCorrectif(o.Type);
        o.ModeDefaillanceId = s.ModeDefaillanceId; o.CauseDefaillanceId = s.CauseDefaillanceId; o.MecanismeDefaillanceId = s.MecanismeDefaillanceId; o.ActionId = s.ActionId;
        o.Diagnostic = Texte(s.Diagnostic, 4000, "Le diagnostic"); o.TravauxRealises = Texte(s.TravauxRealises, 4000, "Les travaux réalisés");
        if (s.CompteurReleve != null)
        {
            if (o.CompteurReleve != s.CompteurReleve && s.CompteurReleve > o.Equipement!.Compteur)
                await EnregistrerReleve(o.Equipement, s.CompteurReleve.Value, s.Fin ?? DateTime.UtcNow, $"Relevé de l'ordre {o.Numero}", o.Id);
            o.CompteurReleve = s.CompteurReleve;
        }
        Toucher(o);
        await db.SaveChangesAsync();
        await MajStatutEquipement(o.EquipementId);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, o.Version };
    }

    /// <summary>Changement d'état d'un ordre de travail, avec ses effets sur l'équipement, le stock et le plan préventif.</summary>
    public async Task<object> Etat(int id, EtatOrdreSaisie s)
    {
        await Autoriser(s.Statut == StatutOrdreTravail.Annule ? ActionDroit.Supprimer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Ordre(id);
        Version(s.Version, o.Version);
        if (o.Statut == s.Statut) return new { o.Id, o.Version };
        if (!GmaoCalculs.TransitionPermise(o.Statut, s.Statut)) throw new ErreurMetier("Ce changement d'état n'est pas permis.");
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var maintenant = DateTime.UtcNow;
        switch (s.Statut)
        {
            case StatutOrdreTravail.EnCours:
                o.Debut ??= maintenant;
                if (o.Statut == StatutOrdreTravail.Termine) o.Fin = null;
                break;
            case StatutOrdreTravail.Termine:
                var manquantes = o.Taches.Where(t => t.Obligatoire && !t.Faite).Select(t => t.Libelle).ToList();
                if (manquantes.Count > 0) throw new ErreurMetier($"Tâches obligatoires non faites : {string.Join(" ; ", manquantes.Take(5))}.");
                if (o.Pieces.Any(x => x.Statut == StatutPieceMaintenance.Prevue && x.Quantite > 0))
                    throw new ErreurMetier("Des pièces prévues ne sont ni consommées ni retirées : sortez-les du stock ou supprimez-les.");
                if (o.Defaillance && p.GmaoCodesObligatoires && (o.ModeDefaillanceId == null || o.CauseDefaillanceId == null))
                    throw new ErreurMetier("Défaillance : indiquez au moins le mode et la cause (ISO 14224) avant de terminer.");
                o.Debut ??= maintenant; o.Fin ??= maintenant;
                if (o.ArretDebut != null) o.ArretFin ??= o.Fin;
                if (string.IsNullOrWhiteSpace(o.TravauxRealises) && o.Taches.Count == 0)
                    throw new ErreurMetier("Décrivez les travaux réalisés avant de terminer.");
                // Chaque fin d'intervention appelle une nouvelle réception par le demandeur
                o.ValideLe = null; o.ValidePar = null; o.Satisfaction = null; o.AvisDemandeur = null;
                break;
            case StatutOrdreTravail.Cloture:
                // Clôture réservée au responsable maintenance, après la validation des travaux par le demandeur
                await droits.Exiger(Modules.GmaoCloture, ActionDroit.Modifier);
                var origine = o.DemandeId == null ? null : await db.DemandesIntervention.AsNoTracking().FirstOrDefaultAsync(d => d.Id == o.DemandeId);
                if (!GmaoCalculs.ValidationAcquise(origine != null && GmaoCalculs.ValidationRequise(origine.Demandeur, origine.Automatique), o.ValideLe, o.Fin, p.GmaoValidationTaciteJours, maintenant))
                    throw new ErreurMetier($"Les travaux attendent la validation du demandeur ({origine!.Demandeur}) : la clôture suit sa réception des travaux.");
                GmaoCalculs.Totaliser(o);
                o.ClotureLe = maintenant; o.CloturePar = acces.Login;
                if (o.PlanId != null)
                {
                    var plan = await db.PlansMaintenance.FirstAsync(x => x.Id == o.PlanId);
                    // Prochaine échéance depuis la date de réalisation (ou depuis le compteur relevé)
                    GmaoCalculs.Replanifier(plan, DateOnly.FromDateTime((o.Fin ?? maintenant).ToLocalTime()), o.CompteurReleve ?? o.Equipement!.Compteur);
                    plan.Version++;
                }
                break;
            case StatutOrdreTravail.Annule:
                o.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation");
                foreach (var pc in o.Pieces.Where(x => x.Statut == StatutPieceMaintenance.Consommee).OrderBy(x => x.ArticleId).ToList())
                    await RetournerPiece(o, pc, $"Annulation de l'ordre {o.Numero}");
                foreach (var pc in o.Pieces.Where(x => x.Statut == StatutPieceMaintenance.Prevue).ToList()) pc.Statut = StatutPieceMaintenance.Retournee;
                if (o.ArretDebut != null) o.ArretFin ??= maintenant;
                if (o.DemandeId != null && await db.DemandesIntervention.FirstOrDefaultAsync(d => d.Id == o.DemandeId) is { } dem)
                { dem.Statut = StatutDemandeIntervention.Annulee; dem.MotifRejet = $"Ordre {o.Numero} annulé : {o.MotifAnnulation}"; }
                break;
        }
        o.Statut = s.Statut;
        GmaoCalculs.Totaliser(o);
        Toucher(o);
        await db.SaveChangesAsync();
        await MajStatutEquipement(o.EquipementId);
        if (s.Statut == StatutOrdreTravail.EnCours && o.ArretDebut != null && o.ArretFin == null && o.Equipement!.Statut is not (StatutEquipement.Reforme or StatutEquipement.Arrete))
            o.Equipement.Statut = StatutEquipement.EnMaintenance;
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, Statut = o.Statut.ToString(), o.Version };
    }

    public async Task<object> CocherTache(int id, int tacheId, TacheOtSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var o = await Ordre(id);
        if (o.Statut is not (StatutOrdreTravail.EnCours or StatutOrdreTravail.Planifie or StatutOrdreTravail.AttentePieces or StatutOrdreTravail.Brouillon))
            throw new ErreurMetier("Les tâches se renseignent sur un ordre ouvert.");
        var t = o.Taches.FirstOrDefault(x => x.Id == tacheId) ?? throw new ErreurMetier("Tâche introuvable.");
        t.Faite = s.Faite; t.Resultat = Texte(s.Resultat, 500, "Le résultat"); t.NonConforme = s.NonConforme;
        t.FaiteLe = s.Faite ? DateTime.UtcNow : null; t.FaitePar = s.Faite ? acces.Login : null;
        Toucher(o);
        await db.SaveChangesAsync();
        return new { o.Id, o.Version };
    }

    public async Task<object> AjouterMainOeuvre(int id, MainOeuvreSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var o = await Ordre(id);
        if (o.Statut is StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule) throw new ErreurMetier("Ordre clôturé ou annulé.");
        if (s.Heures <= 0 || s.Heures > 24) throw new ErreurMetier("Heures : entre 0 et 24 par ligne.");
        if (s.Date > AujourdHui) throw new ErreurMetier("Les heures ne peuvent pas être datées dans le futur.");
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        Employe? e = null;
        if (s.EmployeId != null) e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.EmployeId) ?? throw new ErreurMetier("Intervenant introuvable.");
        var taux = s.TauxHoraire ?? (e?.TauxHoraire > 0 ? e.TauxHoraire : p.GmaoTauxHoraire);
        Positif(taux, "Taux horaire");
        o.MainOeuvre.Add(new MainOeuvreOrdreTravail
        {
            EmployeId = s.EmployeId, Intervenant = e != null ? NomEmploye(e) : Obligatoire(s.Intervenant, 120, "L'intervenant"),
            Date = s.Date, Heures = s.Heures, TauxHoraire = Montant.A3(taux),
        });
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync();
        return new { o.Id, o.Version };
    }

    public async Task<object> SupprimerMainOeuvre(int id, int ligneId)
    {
        await Autoriser(ActionDroit.Modifier);
        var o = await Ordre(id);
        if (o.Statut is StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule) throw new ErreurMetier("Ordre clôturé ou annulé.");
        var l = o.MainOeuvre.FirstOrDefault(x => x.Id == ligneId) ?? throw new ErreurMetier("Ligne introuvable.");
        o.MainOeuvre.Remove(l);
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync();
        return new { o.Id, o.Version };
    }

    /// <summary>Pièce prévue sur l'ordre ; sortie du stock tout de suite si « Consommer ».</summary>
    public async Task<object> AjouterPiece(int id, PieceOtSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Ordre(id);
        Ouvert(o);
        if (s.Quantite <= 0) throw new ErreurMetier("Quantité positive attendue.");
        await DepotAutorise(s.DepotId);
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId && x.GereStock && x.Type == TypeArticle.Article)
            ?? throw new ErreurMetier("Article introuvable ou non géré en stock.");
        var pc = new PieceOrdreTravail { ArticleId = a.Id, DepotId = s.DepotId, Quantite = s.Quantite, LotStockId = s.LotStockId, ZoneId = s.ZoneId,
            NumerosSerie = Texte(s.NumerosSerie, 2000, "Les n° de série"), Statut = StatutPieceMaintenance.Prevue };
        o.Pieces.Add(pc);
        await db.SaveChangesAsync();
        if (s.Consommer) await ConsommerPiece(o, pc, a);
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, o.Version, PieceId = pc.Id };
    }

    public async Task<object> ConsommerPiece(int id, int pieceId)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Ordre(id);
        Ouvert(o);
        var pc = o.Pieces.FirstOrDefault(x => x.Id == pieceId) ?? throw new ErreurMetier("Pièce introuvable.");
        if (pc.Statut != StatutPieceMaintenance.Prevue) throw new ErreurMetier("Cette pièce est déjà sortie ou retirée.");
        await DepotAutorise(pc.DepotId);
        var a = await db.Articles.AsNoTracking().FirstAsync(x => x.Id == pc.ArticleId);
        await ConsommerPiece(o, pc, a);
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, o.Version };
    }

    static string[]? Series(string? s) => string.IsNullOrWhiteSpace(s) ? null
        : s.Split(['\n', '\r', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    async Task ConsommerPiece(OrdreTravail o, PieceOrdreTravail pc, Article a)
    {
        var series = Series(pc.NumerosSerie);
        if (a.Suivi == TypeSuivi.Serie && (series == null || series.Length != pc.Quantite))
            throw new ErreurMetier($"{a.Code} est suivi par n° de série : indiquez {pc.Quantite:0.##} n° de série.");
        var dernier = await db.Mouvements.Where(m => m.OrdreTravailId == o.Id).MaxAsync(m => (int?)m.Id) ?? 0;
        await stock.Sortir(new SortieStock(pc.ArticleId, pc.DepotId, pc.Quantite, pc.LotStockId, pc.ZoneId, series),
            new Contexte(TypeMouvement.ConsommationMaintenance, o.Numero, $"Maintenance {o.Equipement!.Code}", OrdreTravailId: o.Id));
        // Coût réel des allocations (lots, CMUP) plutôt qu'un coût moyen arrondi multiplié par la quantité
        pc.CoutTotal = Montant.A3(await db.Mouvements.Where(m => m.OrdreTravailId == o.Id && m.Id > dernier && m.Type == TypeMouvement.ConsommationMaintenance)
            .SumAsync(m => -m.Quantite * m.CoutUnitaire));
        pc.CoutUnitaire = pc.Quantite == 0 ? 0 : Math.Round(pc.CoutTotal / pc.Quantite, 3);
        pc.Statut = StatutPieceMaintenance.Consommee; pc.ConsommeeLe = DateTime.UtcNow; pc.ConsommeePar = acces.Login;
    }

    /// <summary>Retour au stock d'une pièce consommée (non utilisée) : mêmes quantités, lots et séries, au coût de sortie.</summary>
    public async Task<object> RetournerPiece(int id, int pieceId)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Ordre(id);
        Ouvert(o);
        var pc = o.Pieces.FirstOrDefault(x => x.Id == pieceId) ?? throw new ErreurMetier("Pièce introuvable.");
        await DepotAutorise(pc.DepotId);
        if (pc.Statut == StatutPieceMaintenance.Prevue) o.Pieces.Remove(pc);
        else if (pc.Statut == StatutPieceMaintenance.Consommee) await RetournerPiece(o, pc, $"Retour de l'ordre {o.Numero}");
        else throw new ErreurMetier("Pièce déjà retournée.");
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { o.Id, o.Version };
    }

    async Task RetournerPiece(OrdreTravail o, PieceOrdreTravail pc, string motif)
    {
        // Mouvements de sortie de cette pièce : article, dépôt et quantité sur l'ordre (dernières sorties non encore retournées)
        var sorties = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie)
            .Where(m => m.OrdreTravailId == o.Id && m.ArticleId == pc.ArticleId && m.DepotId == pc.DepotId && m.Type == TypeMouvement.ConsommationMaintenance && m.Quantite < 0)
            .OrderByDescending(m => m.Id).ToListAsync();
        var reste = pc.Quantite;
        foreach (var m in sorties)
        {
            if (reste <= 0) break;
            var q = Math.Min(reste, -m.Quantite);
            await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, q, m.CoutUnitaire, m.LotId, Series: m.NumeroSerie == null ? null : [m.NumeroSerie.Numero]),
                new Contexte(TypeMouvement.RetourMaintenance, o.Numero, motif, OrdreTravailId: o.Id));
            reste -= q;
        }
        if (reste > 0) throw new ErreurMetier("Les mouvements de sortie d'origine sont introuvables : retour impossible.");
        pc.Statut = StatutPieceMaintenance.Retournee;
    }

    public async Task<object> AjouterCoutExterne(int id, CoutExterneSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var o = await Ordre(id);
        if (o.Statut is StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule) throw new ErreurMetier("Ordre clôturé ou annulé.");
        Positif(s.MontantHt, "Montant HT", true);
        if (s.FournisseurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.FournisseurId)) throw new ErreurMetier("Fournisseur introuvable.");
        o.CoutsExternes.Add(new CoutExterneOrdreTravail { FournisseurId = s.FournisseurId, Libelle = Obligatoire(s.Libelle, 200, "Le libellé"),
            Reference = Texte(s.Reference, 80, "La référence"), MontantHt = Montant.A3(s.MontantHt), Date = s.Date });
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync();
        return new { o.Id, o.Version };
    }

    public async Task<object> SupprimerCoutExterne(int id, int ligneId)
    {
        await Autoriser(ActionDroit.Modifier);
        var o = await Ordre(id);
        if (o.Statut is StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule) throw new ErreurMetier("Ordre clôturé ou annulé.");
        var l = o.CoutsExternes.FirstOrDefault(x => x.Id == ligneId) ?? throw new ErreurMetier("Ligne introuvable.");
        o.CoutsExternes.Remove(l);
        GmaoCalculs.Totaliser(o); Toucher(o);
        await db.SaveChangesAsync();
        return new { o.Id, o.Version };
    }

    // ───────────── Planning et indicateurs ─────────────

    /// <summary>Ordres de travail de la période et prochaines échéances prévisionnelles des plans calendaires.</summary>
    public async Task<object> Planning(DateOnly du, DateOnly au, int? depotId, int? technicienId)
    {
        await Autoriser(ActionDroit.Lire);
        if (au < du || au.DayNumber - du.DayNumber > 370) throw new ErreurMetier("Période de planning invalide (un an maximum).");
        var ids = await acces.Depots();
        var ots = db.OrdresTravail.AsNoTracking().Where(o => o.DatePrevue >= du && o.DatePrevue <= au && o.Statut != StatutOrdreTravail.Annule
            && (ids == null || ids.Contains(o.Equipement!.DepotId)));
        if (depotId != null) ots = ots.Where(o => o.Equipement!.DepotId == depotId);
        if (technicienId != null) ots = ots.Where(o => o.TechnicienId == technicienId);
        var ordres = await ots.OrderBy(o => o.DatePrevue).ThenBy(o => o.Priorite).Select(o => new
        {
            o.Id, o.Numero, o.Titre, Type = o.Type.ToString(), Priorite = o.Priorite.ToString(), Statut = o.Statut.ToString(), o.DatePrevue, o.DureeEstimeeHeures,
            Equipement = o.Equipement!.Code + " — " + o.Equipement.Designation, o.TechnicienId,
            Technicien = o.Technicien == null ? null : o.Technicien.Prenom + " " + o.Technicien.Nom,
        }).ToListAsync();
        var plans = await db.PlansMaintenance.AsNoTracking().Include(x => x.Equipement)
            .Where(x => x.Actif && x.Periodicite != PeriodiciteMaintenance.Compteur && x.ProchaineDate != null && x.ProchaineDate <= au
                && (ids == null || ids.Contains(x.Equipement!.DepotId)) && (depotId == null || x.Equipement!.DepotId == depotId)
                && (technicienId == null || x.TechnicienId == technicienId)).ToListAsync();
        var ouverts = await db.OrdresTravail.AsNoTracking().Where(o => o.PlanId != null && o.Statut != StatutOrdreTravail.Annule && o.Statut != StatutOrdreTravail.Cloture)
            .Select(o => o.PlanId!.Value).ToListAsync();
        var previsions = new List<object>();
        foreach (var p in plans)
        {
            var d = p.ProchaineDate!.Value;
            // L'échéance en cours est déjà couverte par un ordre ouvert : on part de la suivante
            if (ouverts.Contains(p.Id)) d = GmaoCalculs.Ajouter(d, p.Periodicite, p.Intervalle);
            for (var n = 0; d <= au && n < 60; n++, d = GmaoCalculs.Ajouter(d, p.Periodicite, p.Intervalle))
                if (d >= du) previsions.Add(new { PlanId = p.Id, p.Code, p.Libelle, Date = d, Type = p.Type.ToString(), p.DureeEstimeeHeures,
                    Equipement = $"{p.Equipement!.Code} — {p.Equipement.Designation}", p.TechnicienId });
        }
        return new { Ordres = ordres, Previsions = previsions };
    }

    /// <summary>
    /// Indicateurs EN 15341 par équipement sur une période : défaillances, arrêts, MTBF, MTTR, disponibilité, coûts par
    /// nature, part du préventif et respect des échéances préventives.
    /// </summary>
    public async Task<object> Indicateurs(DateOnly du, DateOnly au, int? depotId, int? familleId)
    {
        await Autoriser(ActionDroit.Lire);
        if (au < du) throw new ErreurMetier("Période invalide.");
        var debut = du.ToDateTime(TimeOnly.MinValue);
        var fin = au.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var eqs = (await EquipementsVisibles()).AsNoTracking();
        if (depotId != null) eqs = eqs.Where(e => e.DepotId == depotId);
        if (familleId != null) eqs = eqs.Where(e => e.FamilleId == familleId);
        var liste = await eqs.Where(e => e.Statut != StatutEquipement.Reforme || e.DateReforme >= du)
            .Select(e => new { e.Id, e.Code, e.Designation, Famille = e.Famille == null ? null : e.Famille.Libelle, Criticite = e.Criticite.ToString(),
                e.DateMiseEnService, e.CreeLe, e.DateReforme, e.CoutAcquisition, e.ValeurRemplacement }).ToListAsync();
        var idsEq = liste.Select(e => e.Id).ToList();
        var ots = await db.OrdresTravail.AsNoTracking().Where(o => idsEq.Contains(o.EquipementId) && o.Statut != StatutOrdreTravail.Annule
            && ((o.ArretDebut != null && o.ArretDebut < fin && (o.ArretFin == null || o.ArretFin > debut))
                || (o.Fin != null && o.Fin >= debut && o.Fin < fin) || (o.Fin == null && o.CreeLe >= debut && o.CreeLe < fin)))
            .Select(o => new { o.EquipementId, o.Type, o.Statut, o.ArretDebut, o.ArretFin, o.Defaillance, o.Fin, o.Echeance, o.CreeLe,
                o.CoutMainOeuvre, o.CoutPieces, o.CoutExterne, o.CoutTotal, Heures = o.MainOeuvre.Sum(m => (decimal?)m.Heures) ?? 0 }).ToListAsync();
        var lignes = liste.Select(e =>
        {
            var o = ots.Where(x => x.EquipementId == e.Id).ToList();
            var dDebut = (e.DateMiseEnService?.ToDateTime(TimeOnly.MinValue) ?? e.CreeLe.Date) is var mes && mes > debut ? mes : debut;
            var dFin = e.DateReforme?.AddDays(1).ToDateTime(TimeOnly.MinValue) is { } r && r < fin ? r : fin;
            var arrets = o.Where(x => x.ArretDebut != null).Select(x => new ArretEquipement(x.ArretDebut!.Value, x.ArretFin, x.Defaillance))
                .Concat(o.Where(x => x.Defaillance && x.ArretDebut == null && (x.Fin ?? x.CreeLe) >= debut).Select(x => new ArretEquipement(x.Fin ?? x.CreeLe, x.Fin ?? x.CreeLe)));
            var kpi = dFin > dDebut ? GmaoCalculs.Indicateurs(arrets, dDebut, dFin, p.GmaoHeuresParJour) : null;
            var termines = o.Where(x => x.Fin != null && x.Fin >= debut && x.Fin < fin && x.Statut is StatutOrdreTravail.Termine or StatutOrdreTravail.Cloture).ToList();
            return new
            {
                e.Id, e.Code, e.Designation, e.Famille, e.Criticite,
                Ordres = termines.Count, Preventifs = termines.Count(x => GmaoCalculs.EstPreventif(x.Type)), Correctifs = termines.Count(x => GmaoCalculs.EstCorrectif(x.Type)),
                Defaillances = kpi?.Defaillances ?? 0, HeuresArret = kpi?.HeuresArret ?? 0, Mtbf = kpi?.Mtbf, Mttr = kpi?.Mttr, Disponibilite = kpi?.Disponibilite,
                HeuresMainOeuvre = termines.Sum(x => x.Heures),
                CoutMainOeuvre = termines.Sum(x => x.CoutMainOeuvre), CoutPieces = termines.Sum(x => x.CoutPieces), CoutExterne = termines.Sum(x => x.CoutExterne),
                CoutTotal = termines.Sum(x => x.CoutTotal),
                // Ratio coût de maintenance / valeur de remplacement (EN 15341 E3-like), sur la période
                RatioValeur = e.ValeurRemplacement > 0 ? Math.Round(termines.Sum(x => x.CoutTotal) / e.ValeurRemplacement * 100, 2) : (decimal?)null,
            };
        }).OrderByDescending(x => x.CoutTotal).ToList();
        // Respect des échéances préventives : ordres issus d'un plan, réalisés au plus tard à l'échéance (+ tolérance d'un jour)
        var prev = ots.Where(x => x.Echeance != null && x.Fin != null && x.Fin >= debut && x.Fin < fin && GmaoCalculs.EstPreventif(x.Type)).ToList();
        var aTemps = prev.Count(x => DateOnly.FromDateTime(x.Fin!.Value) <= x.Echeance!.Value.AddDays(1));
        var parc = idsEq.Count == 0 ? null : GmaoCalculs.Indicateurs(
            ots.Where(x => x.ArretDebut != null).Select(x => new ArretEquipement(x.ArretDebut!.Value, x.ArretFin, x.Defaillance))
                .Concat(ots.Where(x => x.Defaillance && x.ArretDebut == null).Select(x => new ArretEquipement(x.Fin ?? x.CreeLe, x.Fin ?? x.CreeLe))),
            debut, fin, p.GmaoHeuresParJour, idsEq.Count);
        var totalOt = lignes.Sum(l => l.Ordres);
        return new
        {
            Du = du, Au = au, p.GmaoHeuresParJour, Lignes = lignes, Parc = parc,
            Totaux = new
            {
                Ordres = totalOt, Preventifs = lignes.Sum(l => l.Preventifs), Correctifs = lignes.Sum(l => l.Correctifs),
                PartPreventif = totalOt == 0 ? (decimal?)null : Math.Round(100m * lignes.Sum(l => l.Preventifs) / totalOt, 1),
                HeuresMainOeuvre = lignes.Sum(l => l.HeuresMainOeuvre), CoutMainOeuvre = lignes.Sum(l => l.CoutMainOeuvre),
                CoutPieces = lignes.Sum(l => l.CoutPieces), CoutExterne = lignes.Sum(l => l.CoutExterne), CoutTotal = lignes.Sum(l => l.CoutTotal),
                RespectPreventif = prev.Count == 0 ? (decimal?)null : Math.Round(100m * aTemps / prev.Count, 1), PreventifsEcheance = prev.Count,
            },
        };
    }
}
