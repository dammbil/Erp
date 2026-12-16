using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record CategorieImmoSaisie(string? Code, string? Libelle, NatureImmobilisation Nature, MethodeAmortissement Methode, int DureeMois, decimal? Coefficient,
    string? CompteImmobilisation, string? CompteAmortissement, string? CompteDotation, string? CompteDepreciation, int? FamilleEquipementId, bool Actif = true);
public record CoutSaisie(int? Id, DateOnly? Date, string? Libelle, decimal Montant);
public record ImmobilisationSaisie(string? Code, string? Designation, int CategorieId, int? ParentId, ModeAcquisition ModeAcquisition, DateOnly DateAcquisition,
    int? FournisseurId, int? FactureAchatId, string? ReferencePiece, decimal ValeurResiduelle, MethodeAmortissement? Methode, int? DureeMois, decimal? Coefficient,
    decimal? UnitesTotales, int DepotId, int? ServiceId, int? ResponsableId, string? Localisation, string? NumeroSerie, string? Marque, string? Modele,
    DateOnly? FinGarantie, int? EquipementId, string? Notes, DateOnly? DateReprise, decimal AmortissementsAnterieurs, List<CoutSaisie>? Couts, int Version = 0);
public record MiseEnServiceSaisie(DateOnly Date, decimal? CompteurInitial, bool CreerEquipement, int Version);
public record AffectationImmoSaisie(DateOnly Date, int DepotId, int? ServiceId, int? ResponsableId, string? Localisation, string? Motif, int Version);
public record DepreciationSaisie(DateOnly Date, decimal ValeurRecouvrable, string? Motif, int Version);
public record RevisionPlanSaisie(DateOnly Date, int DureeMois, decimal ValeurResiduelle, string? Motif, int Version);
public record AjoutCoutSaisie(DateOnly Date, string? Libelle, decimal Montant, int? LigneFactureAchatId, int? OrdreTravailId, int Version,
    int? DepotStockId = null, int? ArticleId = null, decimal Quantite = 0, int? LotId = null, List<string>? Series = null);
/// <summary>Biens prélevés dans le stock d'un dépôt : un bien par unité (ou par n° de série), ou un seul bien pour la quantité.</summary>
public record StockImmoSaisie(int DepotStockId, int ArticleId, decimal Quantite, int? LotId, List<string>? Series, bool UnBienParUnite, int CategorieId,
    string? Designation, int DepotId, int? ServiceId, int? ResponsableId, string? Localisation, DateOnly? Date, DateOnly? MiseEnService, bool CreerEquipement,
    decimal ValeurResiduelle = 0, int? DureeMois = null);
public record SortieImmoSaisie(DateOnly Date, TypeSortie Type, decimal Prix, int? AcheteurId, string? Motif, int Version);
public record AcquisitionAchatSaisie(int LigneFactureAchatId, int Nombre, int CategorieId, string? Designation, int DepotId, int? ServiceId, int? ResponsableId,
    string? Localisation, List<int>? LignesFrais, DateOnly? MiseEnService, bool CreerEquipement, decimal ValeurResiduelle = 0, int? DureeMois = null);
public record GenerationDotationsSaisie(DateOnly Au);
public record InventaireImmoSaisie(string? Libelle, DateOnly Date, int? DepotId, int? ServiceId);
public record ConstatSaisie(int? LigneId, string? Code, ConstatInventaire Constat, int? DepotConstateId, int? ServiceConstateId, string? LocalisationConstatee, string? Commentaire);

/// <summary>
/// Immobilisations (NCT 5 / IAS 16, NCT 6 / IAS 38, IAS 36) : acquisition depuis les factures d'achat ou un équipement GMAO, mise en service et
/// affectation (site, service, responsable), plan et dotations d'amortissement, dépréciations, révisions, dépenses capitalisées (dont ordres de
/// travail amélioratifs), sorties (cession, rebut, perte) avec leurs écritures, inventaire physique et tableau des immobilisations.
/// </summary>
public class ImmobilisationService(ErpDbContext db, Droits droits, AccesDepots acces, SequenceService sequences, ComptabiliteService compta, StockService stock)
{
    static readonly MethodeAmortissement[] Amortissables = [MethodeAmortissement.Lineaire, MethodeAmortissement.Degressif, MethodeAmortissement.UnitesOeuvre];

    static string? Texte(string? v, int n, string champ)
    {
        var t = v?.Trim();
        if (t?.Length > n) throw new ErreurMetier($"{champ} : {n} caractères au plus.");
        return string.IsNullOrEmpty(t) ? null : t;
    }

    static string Obligatoire(string? v, int n, string champ) => Texte(v, n, champ) ?? throw new ErreurMetier($"{champ} est obligatoire.");

    static void Positif(decimal v, string champ, bool strict = false)
    {
        if (v < 0 || (strict && v == 0)) throw new ErreurMetier($"{champ} doit être {(strict ? "positif" : "positif ou nul")}.");
    }

    static void Version(int attendue, int actuelle)
    {
        if (attendue != 0 && attendue != actuelle) throw new ConflitGmao("Cette immobilisation a été modifiée par quelqu'un d'autre : rechargez la fiche.");
    }

    static decimal A3(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    async Task<Parametres> Autoriser(ActionDroit action)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ImmoActive) throw new ErreurMetier("Le module Immobilisations est désactivé (Administration › Modules).");
        await droits.Exiger(Modules.Immobilisations, action);
        return p;
    }

    async Task<IQueryable<Immobilisation>> Visibles()
    {
        var ids = await acces.Depots();
        return db.Immobilisations.Where(i => ids == null || ids.Contains(i.DepotId));
    }

    async Task<Immobilisation> Fiche(int id, bool suivi = true)
    {
        var q = (await Visibles()).Include(i => i.Categorie).Include(i => i.Couts);
        var i = await (suivi ? q : q.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Immobilisation introuvable.");
        return i;
    }

    async Task VerifierDepot(int depotId)
    {
        if (!await db.Depots.AnyAsync(d => d.Id == depotId)) throw new ErreurMetier("Site (dépôt) introuvable.");
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(depotId)) throw new ErreurDroit("Ce site (dépôt) ne vous est pas affecté.");
    }

    // ───────────── Comptabilité ─────────────

    async Task<bool> ComptaActive() => await db.Parametres.AsNoTracking().Select(p => p.ComptabiliteActive).FirstAsync();

    async Task<ComptesImmo> ComptesDefaut() => PlansImmo.Comptes((await compta.Comptes()).Plan);

    static string CompteDepreciation(CategorieImmobilisation c) => string.IsNullOrWhiteSpace(c.CompteDepreciation) ? c.CompteAmortissement : c.CompteDepreciation!;

    /// <summary>Écriture d'opérations diverses en brouillard (null si la comptabilité n'est pas active ou rien à passer).</summary>
    async Task<int?> Ecrire(DateOnly date, string libelle, string? reference, List<(string Compte, decimal Debit, decimal Credit, string? Libelle)> lignes, string cle, int? sourceId)
    {
        if (!await ComptaActive()) return null;
        var l = lignes.Where(x => x.Debit != 0 || x.Credit != 0)
            .Select((x, n) => new LigneEcriture { Ordre = n + 1, CompteCode = x.Compte, Debit = A3(x.Debit), Credit = A3(x.Credit), Libelle = x.Libelle ?? libelle }).ToList();
        if (l.Count == 0) return null;
        var e = await compta.Construire("OD", date, libelle, reference, l, "Immobilisation", sourceId, cle);
        db.Ecritures.Add(e);
        await db.SaveChangesAsync();
        return e.Id;
    }

    async Task SupprimerEcriture(int? id, string objet)
    {
        if (id == null) return;
        var e = await db.Ecritures.FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return;
        if (e.Statut == StatutEcriture.Validee) throw new ErreurMetier($"L'écriture {e.Numero} de {objet} est validée : contre-passez-la en comptabilité d'abord.");
        db.Ecritures.Remove(e);
    }

    // ───────────── Calculs ─────────────

    /// <summary>Données d'amortissement d'une immobilisation en service (événements et relevés du compteur compris).</summary>
    async Task<ParametresAmortissement?> Donnees(Immobilisation i, List<EvenementImmobilisation>? evenements = null)
    {
        if (i.DateMiseEnService is not { } debut) return null;
        evenements ??= await db.EvenementsImmobilisation.AsNoTracking().Where(e => e.ImmobilisationId == i.Id).ToListAsync();
        var aj = new List<AjustementAmortissement>();
        foreach (var c in i.Couts.Where(c => c.Date > debut)) aj.Add(new(c.Date, AjoutBrut: c.Montant));
        foreach (var e in evenements)
            switch (e.Type)
            {
                case TypeEvenementImmobilisation.Depreciation: aj.Add(new(e.Date, Depreciation: e.Montant ?? 0)); break;
                case TypeEvenementImmobilisation.RepriseDepreciation: aj.Add(new(e.Date, Depreciation: -(e.Montant ?? 0))); break;
                case TypeEvenementImmobilisation.RevisionPlan: aj.Add(new(e.Date, NouvelleDureeMois: e.NouvelleDureeMois, NouvelleResiduelle: e.NouvelleValeurResiduelle)); break;
            }
        if (i.DateReprise is { } dr && i.AmortissementsAnterieurs > 0) aj.Add(new(dr, CumulImpose: i.AmortissementsAnterieurs));
        Func<DateOnly, decimal>? unites = null;
        if (i.Methode == MethodeAmortissement.UnitesOeuvre && i.EquipementId is { } eq)
        {
            var releves = (await db.Set<ReleveCompteur>().AsNoTracking().Where(r => r.EquipementId == eq).Select(r => new { r.Date, r.Valeur }).ToListAsync())
                .Select(r => (DateOnly.FromDateTime(r.Date.ToLocalTime()), r.Valeur)).ToList();
            var initial = i.CompteurInitial ?? 0;
            unites = d => ImmoCalculs.UnitesConsommees(releves, initial, d);
        }
        return new ParametresAmortissement(i.Methode, debut, i.Couts.Where(c => c.Date <= debut).Sum(c => c.Montant), i.ValeurResiduelle, i.DureeMois,
            i.Coefficient, aj.OrderBy(a => a.Date).ToList(), i.UnitesTotales, unites);
    }

    static void Recalculer(Immobilisation i) => i.ValeurBrute = A3(i.Couts.Sum(c => c.Montant));

    decimal Vnc(Immobilisation i) => A3(i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations);

    // ───────────── Référentiel ─────────────

    public async Task<object> Contexte()
    {
        var p = await Autoriser(ActionDroit.Lire);
        var depots = await acces.FiltrerDepots(db.Depots.AsNoTracking());
        return new
        {
            Categories = await db.CategoriesImmobilisation.AsNoTracking().OrderBy(c => c.Code).ToListAsync(),
            Depots = await depots.OrderBy(d => d.Libelle).Select(d => new { d.Id, Nom = d.Libelle }).ToListAsync(),
            Services = await db.Set<ServiceRh>().AsNoTracking().Where(s => s.Actif).OrderBy(s => s.Libelle).Select(s => new { s.Id, s.Code, s.Libelle, s.DepotId }).ToListAsync(),
            Employes = await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif).OrderBy(e => e.Nom).Select(e => new { e.Id, Nom = e.Prenom + " " + e.Nom, e.Matricule }).ToListAsync(),
            Familles = await db.FamillesEquipement.AsNoTracking().OrderBy(f => f.Libelle).Select(f => new { f.Id, f.Code, f.Libelle }).ToListAsync(),
            Comptes = await ComptesDefaut(), p.ImmoSeuil, p.ImmoCreerEquipement, p.GmaoActive, p.ComptabiliteActive,
        };
    }

    public async Task<object> EnregistrerCategorie(int? id, CategorieImmoSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var c = id == null ? new CategorieImmobilisation() : await db.CategoriesImmobilisation.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Catégorie introuvable.");
        c.Code = Obligatoire(s.Code, 20, "Le code").ToUpperInvariant();
        if (await db.CategoriesImmobilisation.AnyAsync(x => x.Code == c.Code && x.Id != c.Id)) throw new ErreurMetier($"Le code {c.Code} existe déjà.");
        c.Libelle = Obligatoire(s.Libelle, 200, "Le libellé");
        c.Nature = s.Nature; c.Methode = s.Methode; c.DureeMois = s.Methode == MethodeAmortissement.NonAmortissable ? 0 : s.DureeMois;
        c.Coefficient = s.Methode == MethodeAmortissement.Degressif ? s.Coefficient ?? ImmoCalculs.CoefficientDegressif(s.DureeMois) : null;
        if (ImmoCalculs.Erreur(s.Methode, 1, 0, c.DureeMois, c.Coefficient, 1) is { } err) throw new ErreurMetier(err);
        c.CompteImmobilisation = Obligatoire(s.CompteImmobilisation, 20, "Le compte d'immobilisation");
        c.CompteAmortissement = s.Methode == MethodeAmortissement.NonAmortissable ? Texte(s.CompteAmortissement, 20, "Le compte d'amortissement") ?? ""
            : Obligatoire(s.CompteAmortissement, 20, "Le compte d'amortissement");
        c.CompteDotation = Texte(s.CompteDotation, 20, "Le compte de dotation");
        c.CompteDepreciation = Texte(s.CompteDepreciation, 20, "Le compte de dépréciation");
        c.FamilleEquipementId = s.FamilleEquipementId; c.Actif = s.Actif;
        if (id == null) db.CategoriesImmobilisation.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    // ───────────── Registre et fiche ─────────────

    public async Task<object> Registre(string? q, int? categorieId, StatutImmobilisation? statut, int? depotId, int? serviceId, bool? totalementAmorties, int page = 1)
    {
        await Autoriser(ActionDroit.Lire);
        var r = (await Visibles()).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            r = r.Where(i => i.Code.ToLower().Contains(t) || i.Designation.ToLower().Contains(t) || (i.NumeroSerie ?? "").ToLower().Contains(t) || (i.Localisation ?? "").ToLower().Contains(t));
        }
        if (categorieId != null) r = r.Where(i => i.CategorieId == categorieId);
        if (statut != null) r = r.Where(i => i.Statut == statut); else r = r.Where(i => i.Statut != StatutImmobilisation.Sortie);
        if (depotId != null) r = r.Where(i => i.DepotId == depotId);
        if (serviceId != null) r = r.Where(i => i.ServiceId == serviceId);
        if (totalementAmorties == true) r = r.Where(i => i.Statut == StatutImmobilisation.EnService && i.Methode != MethodeAmortissement.NonAmortissable
            && i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations <= i.ValeurResiduelle);
        var total = await r.CountAsync();
        var totaux = await r.GroupBy(_ => 1).Select(g => new { Brut = g.Sum(i => i.ValeurBrute), Amort = g.Sum(i => i.CumulAmortissements), Dep = g.Sum(i => i.CumulDepreciations) }).FirstOrDefaultAsync();
        page = Math.Max(1, page);
        var items = await r.OrderBy(i => i.Code).Skip((page - 1) * 50).Take(50).Select(i => new
        {
            i.Id, i.Code, i.Designation, Categorie = i.Categorie!.Libelle, Statut = i.Statut.ToString(), i.DateAcquisition, i.DateMiseEnService, i.ValeurBrute,
            i.CumulAmortissements, i.CumulDepreciations, Vnc = i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations,
            Site = db.Depots.Where(d => d.Id == i.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            Service = db.Set<ServiceRh>().Where(s => s.Id == i.ServiceId).Select(s => s.Libelle).FirstOrDefault(),
            i.Localisation, i.EquipementId, i.ParentId, i.DateSortie, TypeSortie = i.TypeSortie.ToString(),
        }).ToListAsync();
        return new { Total = total, Page = page, Items = items, Brut = totaux?.Brut ?? 0, Amortissements = totaux?.Amort ?? 0, Depreciations = totaux?.Dep ?? 0,
            Vnc = (totaux?.Brut ?? 0) - (totaux?.Amort ?? 0) - (totaux?.Dep ?? 0) };
    }

    public async Task<object> Detail(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var i = await Fiche(id, false);
        var ev = await db.EvenementsImmobilisation.AsNoTracking().Where(e => e.ImmobilisationId == id).OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToListAsync();
        var p = await Donnees(i, ev);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var dotations = await db.DotationsImmobilisation.AsNoTracking().Where(d => d.ImmobilisationId == id).OrderBy(d => d.Au)
            .Select(d => new { d.Id, d.Au, d.Montant, d.Sortie, Lot = db.LotsDotations.Where(l => l.Id == d.LotDotationsId).Select(l => l.Numero).FirstOrDefault() }).ToListAsync();
        var plan = p == null ? new List<LignePlanAmortissement>() : ImmoCalculs.Plan(p, Math.Max(auj.Year, (i.DateSortie ?? auj).Year));
        var maint = i.EquipementId == null ? null : await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == i.EquipementId
                && (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture))
            .GroupBy(_ => 1).Select(g => new { Ordres = g.Count(), Cout = g.Sum(o => o.CoutTotal), Pannes = g.Count(o => o.Defaillance) }).FirstOrDefaultAsync();
        var otAmelioratifs = await db.OrdresTravail.AsNoTracking().Where(o => i.EquipementId != null && o.EquipementId == i.EquipementId && o.Type == TypeMaintenance.Ameliorative
                && (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture) && o.CoutTotal > 0
                && !db.ElementsCoutImmobilisation.Any(c => c.OrdreTravailId == o.Id))
            .Select(o => new { o.Id, o.Numero, o.Titre, o.CoutTotal, o.Fin }).ToListAsync();
        var composants = await db.Immobilisations.AsNoTracking().Where(x => x.ParentId == id)
            .Select(x => new { x.Id, x.Code, x.Designation, Statut = x.Statut.ToString(), x.ValeurBrute, Vnc = x.ValeurBrute - x.CumulAmortissements - x.CumulDepreciations }).ToListAsync();
        return new
        {
            Immobilisation = new
            {
                i.Id, i.Code, i.Designation, i.CategorieId, Categorie = i.Categorie!.Libelle, Nature = i.Categorie.Nature.ToString(), i.ParentId,
                Parent = i.ParentId == null ? null : await db.Immobilisations.Where(x => x.Id == i.ParentId).Select(x => x.Code + " — " + x.Designation).FirstOrDefaultAsync(),
                Statut = i.Statut.ToString(), ModeAcquisition = i.ModeAcquisition.ToString(), i.DateAcquisition, i.DateMiseEnService, i.FournisseurId,
                Fournisseur = i.FournisseurId == null ? null : await db.Tiers.Where(t => t.Id == i.FournisseurId).Select(t => t.RaisonSociale).FirstOrDefaultAsync(),
                i.FactureAchatId, Facture = i.FactureAchatId == null ? null : await db.FacturesAchat.Where(f => f.Id == i.FactureAchatId).Select(f => f.Numero + " / " + f.NumeroFournisseur).FirstOrDefaultAsync(),
                i.ReferencePiece, i.ValeurBrute, i.ValeurResiduelle, Methode = i.Methode.ToString(), i.DureeMois, i.Coefficient, i.UnitesTotales, i.CompteurInitial,
                i.DateReprise, i.AmortissementsAnterieurs, i.CumulAmortissements, i.CumulDepreciations, Vnc = Vnc(i),
                VncTheorique = p == null ? (decimal?)null : ImmoCalculs.ValeurNette(p, i.DateSortie ?? auj),
                AmortissementTheorique = p == null ? (decimal?)null : ImmoCalculs.Cumul(p, i.DateSortie ?? auj),
                FinAmortissement = p == null || i.Methode == MethodeAmortissement.NonAmortissable || i.Methode == MethodeAmortissement.UnitesOeuvre ? (DateOnly?)null : ImmoCalculs.FinPrevue(p),
                i.DepotId, Site = await db.Depots.Where(d => d.Id == i.DepotId).Select(d => d.Libelle).FirstOrDefaultAsync(),
                i.ServiceId, Service = i.ServiceId == null ? null : await db.Set<ServiceRh>().Where(s => s.Id == i.ServiceId).Select(s => s.Libelle).FirstOrDefaultAsync(),
                i.ResponsableId, Responsable = i.ResponsableId == null ? null : await db.Employes.Where(e => e.Id == i.ResponsableId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefaultAsync(),
                i.Localisation, i.NumeroSerie, i.Marque, i.Modele, i.FinGarantie, i.EquipementId,
                Equipement = i.EquipementId == null ? null : await db.Equipements.Where(e => e.Id == i.EquipementId).Select(e => new { e.Code, e.Designation, Statut = e.Statut.ToString(), e.Compteur, e.UniteCompteur }).FirstOrDefaultAsync(),
                i.Notes, i.DateSortie, TypeSortie = i.TypeSortie.ToString(), i.PrixCession, i.AcheteurId,
                Acheteur = i.AcheteurId == null ? null : await db.Tiers.Where(t => t.Id == i.AcheteurId).Select(t => t.RaisonSociale).FirstOrDefaultAsync(),
                i.MotifSortie, i.ValeurNetteSortie, i.ResultatSortie, i.EcritureSortieId, i.Version, i.CreeLe, i.CreePar, i.ModifieLe, i.ModifiePar,
            },
            Couts = i.Couts.OrderBy(c => c.Date).Select(c => new { c.Id, c.Date, c.Libelle, c.Montant, Origine = c.Origine.ToString(), c.FactureAchatId, c.LigneFactureAchatId, c.OrdreTravailId, c.EcritureId }),
            Evenements = ev.Select(e => new { e.Id, e.Date, Type = e.Type.ToString(), e.Libelle, e.Montant, e.EcritureId, e.Utilisateur, e.CreeLe }),
            Plan = plan, Dotations = dotations, Maintenance = maint, OrdresAmelioratifs = otAmelioratifs, Composants = composants,
        };
    }

    /// <summary>Valeurs proposées pour immobiliser un équipement GMAO existant.</summary>
    public async Task<object> ModeleDepuisEquipement(int equipementId)
    {
        await Autoriser(ActionDroit.Creer);
        var e = await db.Equipements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == equipementId) ?? throw new ErreurMetier("Équipement introuvable.");
        var deja = await db.Immobilisations.Where(i => i.EquipementId == equipementId).Select(i => i.Code).FirstOrDefaultAsync();
        if (deja != null) throw new ErreurMetier($"Cet équipement est déjà l'immobilisation {deja}.");
        var cat = await db.CategoriesImmobilisation.AsNoTracking().Where(c => c.Actif && c.FamilleEquipementId != null && c.FamilleEquipementId == e.FamilleId).Select(c => (int?)c.Id).FirstOrDefaultAsync();
        return new
        {
            e.Designation, CategorieId = cat, e.DateAcquisition, DateMiseEnService = e.DateMiseEnService, e.FournisseurId, e.FactureAchatId, ReferencePiece = e.ReferenceAcquisition,
            Cout = e.CoutAcquisition, e.DepotId, e.ResponsableId, e.Localisation, e.NumeroSerie, Marque = e.Fabricant, e.Modele, e.FinGarantie, EquipementId = e.Id,
            DureeMois = e.DureeVieAnnees * 12, e.Compteur, e.UniteCompteur,
        };
    }

    public async Task<object> Enregistrer(int? id, ImmobilisationSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var cat = await db.CategoriesImmobilisation.FirstOrDefaultAsync(c => c.Id == s.CategorieId) ?? throw new ErreurMetier("Choisissez une catégorie.");
        await VerifierDepot(s.DepotId);
        await using var tx = await db.Database.BeginTransactionAsync();
        Immobilisation i;
        if (id == null)
        {
            if (!cat.Actif) throw new ErreurMetier("Catégorie inactive.");
            i = new Immobilisation { Statut = StatutImmobilisation.EnCours, CreePar = acces.Login };
            i.Code = await sequences.Code("IMM", s.Code, c => db.Immobilisations.AnyAsync(x => x.Code == c));
            db.Immobilisations.Add(i);
        }
        else
        {
            i = await Fiche(id.Value);
            Version(s.Version, i.Version);
            if (i.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier("Immobilisation sortie : elle ne se modifie plus.");
        }
        var enService = i.Statut == StatutImmobilisation.EnService;
        i.Designation = Obligatoire(s.Designation, 200, "La désignation");
        if (s.ParentId != null)
        {
            if (s.ParentId == i.Id || !await db.Immobilisations.AnyAsync(x => x.Id == s.ParentId && x.Statut != StatutImmobilisation.Sortie && x.ParentId == null))
                throw new ErreurMetier("Immobilisation principale invalide (un composant se rattache à une immobilisation qui n'est pas elle-même un composant).");
        }
        i.ParentId = s.ParentId;
        i.DepotId = s.DepotId; i.ServiceId = s.ServiceId; i.ResponsableId = s.ResponsableId; i.Localisation = Texte(s.Localisation, 200, "La localisation");
        i.NumeroSerie = Texte(s.NumeroSerie, 100, "Le n° de série"); i.Marque = Texte(s.Marque, 100, "La marque"); i.Modele = Texte(s.Modele, 100, "Le modèle");
        i.FinGarantie = s.FinGarantie; i.Notes = Texte(s.Notes, 2000, "Les notes"); i.ReferencePiece = Texte(s.ReferencePiece, 100, "La référence");
        if (s.EquipementId != i.EquipementId)
        {
            if (s.EquipementId != null && await db.Immobilisations.AnyAsync(x => x.EquipementId == s.EquipementId && x.Id != i.Id))
                throw new ErreurMetier("Cet équipement est déjà rattaché à une autre immobilisation.");
            if (s.EquipementId != null && !await db.Equipements.AnyAsync(x => x.Id == s.EquipementId)) throw new ErreurMetier("Équipement introuvable.");
            i.EquipementId = s.EquipementId;
        }
        if (!enService)
        {
            // Avant la mise en service : données d'acquisition et d'amortissement librement modifiables
            i.CategorieId = cat.Id; i.ModeAcquisition = s.ModeAcquisition; i.DateAcquisition = s.DateAcquisition;
            i.FournisseurId = s.FournisseurId; i.FactureAchatId = s.FactureAchatId;
            i.Methode = s.Methode ?? cat.Methode;
            i.DureeMois = i.Methode == MethodeAmortissement.NonAmortissable ? 0 : s.DureeMois ?? cat.DureeMois;
            i.Coefficient = i.Methode == MethodeAmortissement.Degressif ? s.Coefficient ?? cat.Coefficient ?? ImmoCalculs.CoefficientDegressif(i.DureeMois) : null;
            i.UnitesTotales = i.Methode == MethodeAmortissement.UnitesOeuvre ? s.UnitesTotales : null;
            if (i.Methode == MethodeAmortissement.UnitesOeuvre && s.EquipementId == null)
                throw new ErreurMetier("L'amortissement selon l'usage lit le compteur d'un équipement GMAO : rattachez l'équipement.");
            // Éléments de coût saisis (les lignes de facture et ordres de travail restent tels quels)
            var saisis = s.Couts ?? [];
            var gardes = saisis.Where(c => c.Id != null).Select(c => c.Id!.Value).ToHashSet();
            foreach (var c in i.Couts.Where(c => c.Origine is OrigineCout.Saisie or OrigineCout.Reprise && !gardes.Contains(c.Id)).ToList()) i.Couts.Remove(c);
            foreach (var c in saisis)
            {
                var el = c.Id == null ? null : i.Couts.FirstOrDefault(x => x.Id == c.Id);
                if (el != null && el.Origine is not (OrigineCout.Saisie or OrigineCout.Reprise)) continue;
                Positif(c.Montant, "Le montant du coût");
                if (el == null) { el = new ElementCoutImmobilisation { Origine = s.ModeAcquisition == ModeAcquisition.Reprise ? OrigineCout.Reprise : OrigineCout.Saisie }; i.Couts.Add(el); }
                el.Date = c.Date ?? s.DateAcquisition; el.Libelle = Obligatoire(c.Libelle, 250, "Le libellé du coût"); el.Montant = A3(c.Montant);
            }
            Recalculer(i);
            Positif(s.ValeurResiduelle, "La valeur résiduelle");
            i.ValeurResiduelle = A3(s.ValeurResiduelle);
            if (ImmoCalculs.Erreur(i.Methode, i.ValeurBrute, i.ValeurResiduelle, i.DureeMois, i.Coefficient, i.UnitesTotales ?? (i.Methode == MethodeAmortissement.UnitesOeuvre ? 0 : 1)) is { } err)
                throw new ErreurMetier(err);
            // Reprise d'un bien déjà amorti (avant l'ERP)
            Positif(s.AmortissementsAnterieurs, "Les amortissements antérieurs");
            if (s.AmortissementsAnterieurs > 0 && s.DateReprise == null) throw new ErreurMetier("Indiquez la date des amortissements antérieurs repris.");
            if (s.AmortissementsAnterieurs > i.ValeurBrute - i.ValeurResiduelle) throw new ErreurMetier("Les amortissements antérieurs dépassent la base amortissable.");
            i.DateReprise = s.AmortissementsAnterieurs > 0 ? s.DateReprise : null;
            i.AmortissementsAnterieurs = A3(s.AmortissementsAnterieurs);
            i.CumulAmortissements = i.AmortissementsAnterieurs;
        }
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        if (id == null) await Evenement(i, i.DateAcquisition, TypeEvenementImmobilisation.Creation, $"Création ({ModeLibelle(i.ModeAcquisition)})", i.ValeurBrute, depot: i.DepotId, service: i.ServiceId, responsable: i.ResponsableId, localisation: i.Localisation);
        await SynchroniserEquipement(i);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { i.Id, i.Code, i.Version };
    }

    static string ModeLibelle(ModeAcquisition m) => m switch
    {
        ModeAcquisition.Achat => "achat", ModeAcquisition.ProductionPropre => "production immobilisée", ModeAcquisition.Apport => "apport",
        ModeAcquisition.Don => "don", ModeAcquisition.Reprise => "reprise de l'existant", _ => "location-financement",
    };

    async Task Evenement(Immobilisation i, DateOnly date, TypeEvenementImmobilisation type, string libelle, decimal? montant = null, int? ecriture = null,
        int? depot = null, int? service = null, int? responsable = null, string? localisation = null, int? duree = null, decimal? residuelle = null)
    {
        db.EvenementsImmobilisation.Add(new EvenementImmobilisation
        {
            ImmobilisationId = i.Id, Date = date, Type = type, Libelle = libelle.Length > 500 ? libelle[..500] : libelle, Montant = montant, EcritureId = ecriture,
            DepotId = depot, ServiceId = service, ResponsableId = responsable, Localisation = localisation, NouvelleDureeMois = duree, NouvelleValeurResiduelle = residuelle,
            Utilisateur = acces.Login,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>L'équipement GMAO rattaché suit le site, l'emplacement, le responsable et les données d'acquisition de l'immobilisation.</summary>
    async Task SynchroniserEquipement(Immobilisation i)
    {
        if (i.EquipementId == null) return;
        var e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == i.EquipementId);
        if (e == null || e.Statut == StatutEquipement.Reforme) return;
        e.DepotId = i.DepotId; e.Localisation = i.Localisation ?? e.Localisation; e.ResponsableId = i.ResponsableId ?? e.ResponsableId;
        e.DateAcquisition ??= i.DateAcquisition; e.DateMiseEnService ??= i.DateMiseEnService; e.FournisseurId ??= i.FournisseurId; e.FactureAchatId ??= i.FactureAchatId;
        e.CoutAcquisition = i.ValeurBrute; e.NumeroSerie ??= i.NumeroSerie; e.Fabricant ??= i.Marque; e.Modele ??= i.Modele; e.FinGarantie ??= i.FinGarantie;
        e.Version++; e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
    }

    public async Task<object> Supprimer(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var i = await Fiche(id);
        if (i.Statut != StatutImmobilisation.EnCours) throw new ErreurMetier("Seule une immobilisation pas encore mise en service se supprime ; sinon, enregistrez sa sortie.");
        if (await db.Immobilisations.AnyAsync(x => x.ParentId == id)) throw new ErreurMetier("Supprimez d'abord ses composants.");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var c in i.Couts) await SupprimerEcriture(c.EcritureId, "reclassement");
        await RemettreEnStock(i, $"Suppression de l'immobilisation {i.Code}");
        db.EvenementsImmobilisation.RemoveRange(db.EvenementsImmobilisation.Where(e => e.ImmobilisationId == id));
        db.LignesInventaireImmobilisation.RemoveRange(db.LignesInventaireImmobilisation.Where(l => l.ImmobilisationId == id));
        db.Immobilisations.Remove(i);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Id = id };
    }

    // ───────────── Acquisition depuis les achats ─────────────

    /// <summary>Lignes de factures fournisseurs à immobiliser : imputées à un compte d'immobilisation, ou biens non stockés au-dessus du seuil.</summary>
    public async Task<object> AImmobiliser(int jours = 365, bool tout = false)
    {
        var p = await Autoriser(ActionDroit.Lire);
        var k = await compta.Comptes();
        var prefixes = string.Equals(k.Plan, "JO", StringComparison.OrdinalIgnoreCase) ? new[] { "11" } : new[] { "21", "22", "23" };
        var depuis = DateOnly.FromDateTime(DateTime.Today.AddDays(-Math.Clamp(jours, 1, 3660)));
        var lignes = await db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && f.Date >= depuis && f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee)
            .SelectMany(f => f.Lignes.Select(l => new { Facture = f, Ligne = l }))
            .Where(x => x.Ligne.MontantHt > 0).OrderByDescending(x => x.Facture.Date).Take(3000)
            .Select(x => new
            {
                x.Facture.Id, x.Facture.Numero, x.Facture.NumeroFournisseur, x.Facture.Date, Fournisseur = x.Facture.Fournisseur!.RaisonSociale, x.Facture.FournisseurId,
                Ligne = x.Ligne, Article = x.Ligne.Article, x.Ligne.CategorieCharge,
                Immobilise = db.ElementsCoutImmobilisation.Where(e => e.LigneFactureAchatId == x.Ligne.Id).Sum(e => (decimal?)e.Montant) ?? 0,
            }).ToListAsync();
        var r = new List<object>();
        foreach (var x in lignes)
        {
            var compte = await compta.CompteLigneAchat(x.Ligne, k);
            var classeImmo = prefixes.Any(compte.StartsWith);
            var reste = A3(x.Ligne.MontantHt - x.Immobilise);
            var candidat = classeImmo || (x.Article == null || x.Article.Stockable == false) && x.Ligne.MontantHt >= p.ImmoSeuil;
            if (!tout && (reste <= 0 || !candidat)) continue;
            r.Add(new
            {
                FactureId = x.Id, x.Numero, x.NumeroFournisseur, x.Date, x.Fournisseur, x.FournisseurId, LigneId = x.Ligne.Id, x.Ligne.Designation, x.Ligne.Quantite,
                x.Ligne.MontantHt, x.Immobilise, Reste = reste, Compte = compte, ClasseImmobilisation = classeImmo,
            });
            if (r.Count >= 500) break;
        }
        return r;
    }

    /// <summary>
    /// Immobilise une ligne de facture : un bien par unité (ou le nombre demandé), coût réparti, frais accessoires (transport, installation…)
    /// d'autres lignes de la même facture ajoutés au prorata (IAS 16.16-17). Si la facture est déjà comptabilisée, écriture de reclassement.
    /// </summary>
    public async Task<object> DepuisAchat(AcquisitionAchatSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        var cat = await db.CategoriesImmobilisation.FirstOrDefaultAsync(c => c.Id == s.CategorieId && c.Actif) ?? throw new ErreurMetier("Choisissez une catégorie active.");
        await VerifierDepot(s.DepotId);
        var ligne = await db.Set<LigneFactureAchat>().Include(l => l.Article).Include(l => l.CategorieCharge).FirstOrDefaultAsync(l => l.Id == s.LigneFactureAchatId)
            ?? throw new ErreurMetier("Ligne de facture introuvable.");
        var f = await db.FacturesAchat.Include(x => x.Lignes).ThenInclude(l => l.Article).Include(x => x.Lignes).ThenInclude(l => l.CategorieCharge)
            .FirstAsync(x => x.Id == ligne.FactureAchatId);
        if (f.EstAvoir || f.Statut is StatutFactureAchat.Brouillon or StatutFactureAchat.Annulee) throw new ErreurMetier("Seule une facture validée s'immobilise.");
        var n = Math.Clamp(s.Nombre, 1, 500);
        decimal Reste(LigneFactureAchat l) => l.MontantHt - db.ElementsCoutImmobilisation.Where(e => e.LigneFactureAchatId == l.Id).Sum(e => (decimal?)e.Montant).GetValueOrDefault();
        var principal = A3(Reste(ligne));
        if (principal <= 0) throw new ErreurMetier("Cette ligne est déjà entièrement immobilisée.");
        var frais = new List<(LigneFactureAchat L, decimal Montant)>();
        foreach (var fid in (s.LignesFrais ?? []).Distinct().Where(x => x != ligne.Id))
        {
            var l = f.Lignes.FirstOrDefault(x => x.Id == fid) ?? throw new ErreurMetier("Ligne de frais introuvable sur cette facture.");
            var m = A3(Reste(l));
            if (m > 0) frais.Add((l, m));
        }
        var k = await compta.Comptes();
        var dejaComptabilisee = await db.Ecritures.AsNoTracking().AnyAsync(e => e.CleSource == $"FA:{f.Id}");
        await using var tx = await db.Database.BeginTransactionAsync();
        var parts = ImmoCalculs.Repartir(principal, n);
        var partsFrais = frais.Select(x => ImmoCalculs.Repartir(x.Montant, n)).ToList();
        var crees = new List<Immobilisation>();
        for (var j = 0; j < n; j++)
        {
            var i = new Immobilisation
            {
                Code = await sequences.Code("IMM", null, c => db.Immobilisations.AnyAsync(x => x.Code == c)),
                Designation = SupervisionCalculs.Tronquer(Texte(s.Designation, 200, "La désignation") ?? ligne.Designation, 200) + (n > 1 ? $" ({j + 1}/{n})" : ""),
                CategorieId = cat.Id, Statut = StatutImmobilisation.EnCours, ModeAcquisition = ModeAcquisition.Achat, DateAcquisition = f.Date,
                FournisseurId = f.FournisseurId, FactureAchatId = f.Id, ReferencePiece = SupervisionCalculs.Tronquer(f.NumeroFournisseur, 100),
                Methode = cat.Methode, DureeMois = s.DureeMois ?? cat.DureeMois, Coefficient = cat.Methode == MethodeAmortissement.Degressif ? cat.Coefficient : null,
                DepotId = s.DepotId, ServiceId = s.ServiceId, ResponsableId = s.ResponsableId, Localisation = Texte(s.Localisation, 200, "La localisation"),
                ValeurResiduelle = A3(Math.Max(0, s.ValeurResiduelle)), CreePar = acces.Login, ModifiePar = acces.Login,
            };
            i.Couts.Add(new ElementCoutImmobilisation { Date = f.Date, Libelle = SupervisionCalculs.Tronquer(ligne.Designation, 250), Montant = parts[j], Origine = OrigineCout.FactureAchat, FactureAchatId = f.Id, LigneFactureAchatId = ligne.Id });
            for (var x = 0; x < frais.Count; x++)
                i.Couts.Add(new ElementCoutImmobilisation { Date = f.Date, Libelle = SupervisionCalculs.Tronquer("Frais : " + frais[x].L.Designation, 250), Montant = partsFrais[x][j], Origine = OrigineCout.FactureAchat, FactureAchatId = f.Id, LigneFactureAchatId = frais[x].L.Id });
            Recalculer(i);
            if (i.ValeurResiduelle > i.ValeurBrute) i.ValeurResiduelle = 0;
            db.Immobilisations.Add(i);
            await db.SaveChangesAsync();
            await Evenement(i, f.Date, TypeEvenementImmobilisation.Creation, $"Acquisition — facture {f.Numero} ({f.NumeroFournisseur})", i.ValeurBrute, depot: i.DepotId, service: i.ServiceId, responsable: i.ResponsableId, localisation: i.Localisation);
            if (dejaComptabilisee)
            {
                // Facture déjà comptabilisée en charges : reclassement vers le compte d'immobilisation
                var lignesEcr = new List<(string, decimal, decimal, string?)>();
                foreach (var c in i.Couts)
                {
                    var src = f.Lignes.First(l => l.Id == c.LigneFactureAchatId);
                    var compte = await compta.CompteLigneAchat(src, k);
                    if (compte == cat.CompteImmobilisation) continue;
                    lignesEcr.Add((cat.CompteImmobilisation, c.Montant, 0, null));
                    lignesEcr.Add((compte, 0, c.Montant, null));
                }
                var ecr = await Ecrire(f.Date, $"Immobilisation {i.Code} — reclassement facture {f.Numero}", i.Code, lignesEcr, $"IMR:{i.Id}", i.Id);
                foreach (var c in i.Couts) c.EcritureId = ecr;
            }
            crees.Add(i);
        }
        await db.SaveChangesAsync();
        if (s.MiseEnService is { } ms)
            foreach (var i in crees) await MettreEnServiceInterne(i, ms, null, s.CreerEquipement && cat.Nature == NatureImmobilisation.Corporelle);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Crees = crees.Count, Codes = crees.Select(i => i.Code).ToList(), Ids = crees.Select(i => i.Id).ToList() };
    }

    // ───────────── Depuis le stock des dépôts ─────────────

    /// <summary>Sortie de stock (type « Immobilisation ») au coût de sortie (CMUP ou lot) ; renvoie la valeur et un libellé.</summary>
    async Task<(decimal Montant, string Libelle)> PreleverStock(Immobilisation i, int articleId, int depotId, decimal quantite, int? lotId, List<string>? series, DateOnly date, string motif)
    {
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == articleId && x.GereStock && x.Type == TypeArticle.Article)
            ?? throw new ErreurMetier("Article introuvable ou non géré en stock.");
        var sn = (series ?? []).Select(x => x.Trim()).Where(x => x != "").Distinct().ToList();
        if (a.Suivi == TypeSuivi.Serie)
        {
            if (sn.Count == 0) throw new ErreurMetier($"Choisissez le ou les n° de série de {a.Code}.");
            quantite = sn.Count;
        }
        Positif(quantite, "La quantité", true);
        var cu = await stock.Sortir(new SortieStock(a.Id, depotId, quantite, lotId, null, sn.Count > 0 ? sn : null),
            new Contexte(TypeMouvement.SortieImmobilisation, i.Code, motif, Date: date.ToDateTime(TimeOnly.FromDateTime(DateTime.Now)), ImmobilisationId: i.Id));
        var montant = A3(cu * quantite);
        if (montant <= 0) throw new ErreurMetier($"{a.Code} n'a pas de coût en stock : renseignez son coût d'achat avant de l'immobiliser.");
        var libelle = $"{a.Code} — {a.Designation}" + (quantite != 1 ? $" × {quantite:0.###}" : "") + (sn.Count > 0 ? $" (n° {string.Join(", ", sn)})" : "");
        return (montant, SupervisionCalculs.Tronquer(libelle, 250));
    }

    /// <summary>Annule les prélèvements en stock d'une fiche supprimée : remise en stock au coût de sortie, mêmes lots et n° de série.</summary>
    async Task RemettreEnStock(Immobilisation i, string motif)
    {
        var sorties = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie)
            .Where(m => m.ImmobilisationId == i.Id && m.Type == TypeMouvement.SortieImmobilisation && m.Quantite < 0).OrderBy(m => m.Id).ToListAsync();
        foreach (var m in sorties)
            await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, -m.Quantite, m.CoutUnitaire, m.LotId, Series: m.NumeroSerie == null ? null : [m.NumeroSerie.Numero]),
                new Contexte(TypeMouvement.RetourImmobilisation, i.Code, motif, ImmobilisationId: i.Id));
    }

    /// <summary>
    /// Immobilise des biens pris dans le stock d'un dépôt (matériel acheté pour la revente ou le stock, puis affecté à l'usage interne) :
    /// sortie de stock, un bien par n° de série ou par unité (ou un seul bien), écriture d'entrée en immobilisation (crédit : production immobilisée).
    /// </summary>
    public async Task<object> DepuisStock(StockImmoSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        var cat = await db.CategoriesImmobilisation.FirstOrDefaultAsync(c => c.Id == s.CategorieId && c.Actif) ?? throw new ErreurMetier("Choisissez une catégorie active.");
        await VerifierDepot(s.DepotId);
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId && x.GereStock && x.Type == TypeArticle.Article)
            ?? throw new ErreurMetier("Article introuvable ou non géré en stock.");
        var date = s.Date ?? DateOnly.FromDateTime(DateTime.Today);
        var series = (s.Series ?? []).Select(x => x.Trim()).Where(x => x != "").Distinct().ToList();
        // Découpage : un bien par n° de série, par unité (quantité entière) ou un seul bien pour toute la quantité
        List<(decimal Quantite, List<string>? Series)> biens;
        if (a.Suivi == TypeSuivi.Serie)
        {
            if (series.Count == 0) throw new ErreurMetier("Choisissez les n° de série à immobiliser.");
            biens = s.UnBienParUnite || series.Count == 1 ? series.Select(x => (1m, (List<string>?)[x])).ToList() : [(series.Count, series)];
        }
        else
        {
            Positif(s.Quantite, "La quantité", true);
            if (s.UnBienParUnite)
            {
                if (s.Quantite != Math.Floor(s.Quantite) || s.Quantite > 500) throw new ErreurMetier("Un bien par unité : quantité entière, 500 au plus.");
                biens = Enumerable.Range(0, (int)s.Quantite).Select(_ => (1m, (List<string>?)null)).ToList();
            }
            else biens = [(s.Quantite, null)];
        }
        var k = await ComptesDefaut();
        await using var tx = await db.Database.BeginTransactionAsync();
        var crees = new List<Immobilisation>();
        var n = biens.Count;
        for (var j = 0; j < n; j++)
        {
            var (q, sn) = biens[j];
            var i = new Immobilisation
            {
                Code = await sequences.Code("IMM", null, c => db.Immobilisations.AnyAsync(x => x.Code == c)),
                Designation = SupervisionCalculs.Tronquer(Texte(s.Designation, 200, "La désignation") ?? a.Designation, 200) + (n > 1 && sn == null ? $" ({j + 1}/{n})" : ""),
                CategorieId = cat.Id, Statut = StatutImmobilisation.EnCours, ModeAcquisition = ModeAcquisition.Achat, DateAcquisition = date,
                ReferencePiece = SupervisionCalculs.Tronquer($"Stock {a.Code}", 100), NumeroSerie = sn is [var un] ? SupervisionCalculs.Tronquer(un, 100) : null,
                Methode = cat.Methode, DureeMois = s.DureeMois ?? cat.DureeMois, Coefficient = cat.Methode == MethodeAmortissement.Degressif ? cat.Coefficient : null,
                DepotId = s.DepotId, ServiceId = s.ServiceId, ResponsableId = s.ResponsableId, Localisation = Texte(s.Localisation, 200, "La localisation"),
                ValeurResiduelle = A3(Math.Max(0, s.ValeurResiduelle)), CreePar = acces.Login, ModifiePar = acces.Login,
            };
            db.Immobilisations.Add(i);
            await db.SaveChangesAsync();
            var (montant, libelle) = await PreleverStock(i, a.Id, s.DepotStockId, q, s.LotId, sn, date, $"Immobilisation {i.Code}");
            var el = new ElementCoutImmobilisation { Date = date, Libelle = libelle, Montant = montant, Origine = OrigineCout.Stock, ArticleId = a.Id, DepotStockId = s.DepotStockId, QuantiteStock = q };
            i.Couts.Add(el);
            Recalculer(i);
            if (i.ValeurResiduelle > i.ValeurBrute) i.ValeurResiduelle = 0;
            await db.SaveChangesAsync();
            el.EcritureId = await Ecrire(date, $"Immobilisation {i.Code} — prélèvement en stock {a.Code}", i.Code,
                [(cat.CompteImmobilisation, montant, 0, null), (k.ProductionImmobilisee, 0, montant, null)], $"IMK:{i.Id}", i.Id);
            await Evenement(i, date, TypeEvenementImmobilisation.Creation, $"Prélevé dans le stock : {libelle}", i.ValeurBrute, el.EcritureId,
                depot: i.DepotId, service: i.ServiceId, responsable: i.ResponsableId, localisation: i.Localisation);
            crees.Add(i);
        }
        await db.SaveChangesAsync();
        if (s.MiseEnService is { } ms)
            foreach (var i in crees) await MettreEnServiceInterne(i, ms, null, s.CreerEquipement && cat.Nature == NatureImmobilisation.Corporelle);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Crees = crees.Count, Codes = crees.Select(i => i.Code).ToList(), Ids = crees.Select(i => i.Id).ToList() };
    }

    // ───────────── Mise en service, affectation, événements de vie ─────────────

    public async Task<object> MettreEnService(int id, MiseEnServiceSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        await using var tx = await db.Database.BeginTransactionAsync();
        await MettreEnServiceInterne(i, s.Date, s.CompteurInitial, s.CreerEquipement);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { i.Id, i.Version, i.EquipementId };
    }

    async Task MettreEnServiceInterne(Immobilisation i, DateOnly date, decimal? compteur, bool creerEquipement)
    {
        if (i.Statut != StatutImmobilisation.EnCours) throw new ErreurMetier("Cette immobilisation est déjà en service ou sortie.");
        if (date < i.DateAcquisition) throw new ErreurMetier("La mise en service ne peut pas précéder l'acquisition.");
        if (i.ValeurBrute <= 0 && i.Methode != MethodeAmortissement.NonAmortissable) throw new ErreurMetier("Renseignez le coût d'acquisition avant la mise en service.");
        if (i.Couts.Any(c => c.Date > date)) throw new ErreurMetier("Des éléments de coût sont datés après la mise en service : corrigez leur date ou la date de mise en service.");
        i.DateMiseEnService = date; i.Statut = StatutImmobilisation.EnService;
        if (i.DateReprise != null && i.DateReprise < date) i.DateReprise = date;
        var cat = i.Categorie ?? await db.CategoriesImmobilisation.FirstAsync(c => c.Id == i.CategorieId);
        if (creerEquipement && i.EquipementId == null && await db.Parametres.AsNoTracking().Select(p => p.GmaoActive).FirstAsync())
        {
            var e = new Equipement
            {
                Code = await sequences.Code("EQP", null, c => db.Equipements.AnyAsync(x => x.Code == c)), Designation = i.Designation, FamilleId = cat.FamilleEquipementId,
                DepotId = i.DepotId, Localisation = i.Localisation, Criticite = CriticiteEquipement.B, Statut = StatutEquipement.EnService, Fabricant = i.Marque, Modele = i.Modele,
                NumeroSerie = i.NumeroSerie, DateAcquisition = i.DateAcquisition, FournisseurId = i.FournisseurId, FactureAchatId = i.FactureAchatId, ReferenceAcquisition = i.ReferencePiece,
                CoutAcquisition = i.ValeurBrute, DateMiseEnService = date, FinGarantie = i.FinGarantie, DureeVieAnnees = i.DureeMois > 0 ? (int)Math.Ceiling(i.DureeMois / 12m) : null,
                ResponsableId = i.ResponsableId, ValeurRemplacement = i.ValeurBrute, Notes = $"Créé depuis l'immobilisation {i.Code}.", CreePar = acces.Login, ModifiePar = acces.Login,
            };
            db.Equipements.Add(e);
            await db.SaveChangesAsync();
            i.EquipementId = e.Id;
        }
        if (i.Methode == MethodeAmortissement.UnitesOeuvre)
            i.CompteurInitial = compteur ?? (i.EquipementId == null ? 0 : await db.Equipements.Where(e => e.Id == i.EquipementId).Select(e => e.Compteur).FirstAsync());
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await Evenement(i, date, TypeEvenementImmobilisation.MiseEnService, "Mise en service : début de l'amortissement" + (i.EquipementId != null ? " ; équipement GMAO rattaché" : ""),
            i.ValeurBrute, depot: i.DepotId, service: i.ServiceId, responsable: i.ResponsableId, localisation: i.Localisation);
    }

    /// <summary>
    /// Annule la mise en service pour corriger une erreur de saisie (coût d'entrée, catégorie, durée, mode d'amortissement) :
    /// possible tant qu'aucun amortissement n'est enregistré et qu'aucune dépréciation ni révision du plan n'a été saisie.
    /// L'immobilisation redevient « en cours » et sa fiche se modifie librement ; l'équipement GMAO rattaché est conservé.
    /// </summary>
    public async Task<object> AnnulerMiseEnService(int id)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        if (i.Statut != StatutImmobilisation.EnService) throw new ErreurMetier("Cette immobilisation n'est pas en service.");
        var dotation = await db.DotationsImmobilisation.AsNoTracking().Where(d => d.ImmobilisationId == id).OrderByDescending(d => d.Au)
            .Select(d => new { d.Au, Lot = db.LotsDotations.Where(l => l.Id == d.LotDotationsId).Select(l => l.Numero).FirstOrDefault() }).FirstOrDefaultAsync();
        if (dotation != null)
            throw new ErreurMetier($"Des amortissements sont enregistrés (lot {dotation.Lot}, au {dotation.Au:dd/MM/yyyy}) : annulez d'abord ces lots (Dotations aux amortissements), "
                + "ou corrigez la valeur par « Réviser le plan » / « Ajouter une dépense ».");
        if (await db.EvenementsImmobilisation.AnyAsync(e => e.ImmobilisationId == id && (e.Type == TypeEvenementImmobilisation.Depreciation
                || e.Type == TypeEvenementImmobilisation.RepriseDepreciation || e.Type == TypeEvenementImmobilisation.RevisionPlan)))
            throw new ErreurMetier("Une dépréciation ou une révision du plan a été saisie sur ce bien : la mise en service ne peut plus être annulée.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var date = i.DateMiseEnService!.Value;
        i.Statut = StatutImmobilisation.EnCours; i.DateMiseEnService = null; i.CompteurInitial = null;
        i.CumulAmortissements = i.AmortissementsAnterieurs;
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await Evenement(i, date, TypeEvenementImmobilisation.AnnulationMiseEnService, $"Annulation de la mise en service du {date:dd/MM/yyyy} (correction de la fiche)");
        await tx.CommitAsync();
        return new { i.Id, i.Version };
    }

    /// <summary>Affectation ou transfert : site, service, responsable, emplacement (historisés ; l'équipement GMAO suit).</summary>
    public async Task<object> Affecter(int id, AffectationImmoSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        if (i.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier("Immobilisation sortie.");
        await VerifierDepot(s.DepotId);
        if (s.ServiceId != null && !await db.Set<ServiceRh>().AnyAsync(x => x.Id == s.ServiceId)) throw new ErreurMetier("Service introuvable.");
        if (s.ResponsableId != null && !await db.Employes.AnyAsync(x => x.Id == s.ResponsableId)) throw new ErreurMetier("Employé introuvable.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var anciens = $"{await db.Depots.Where(d => d.Id == i.DepotId).Select(d => d.Libelle).FirstOrDefaultAsync()}"
            + (i.ServiceId == null ? "" : " / " + await db.Set<ServiceRh>().Where(x => x.Id == i.ServiceId).Select(x => x.Libelle).FirstOrDefaultAsync());
        i.DepotId = s.DepotId; i.ServiceId = s.ServiceId; i.ResponsableId = s.ResponsableId; i.Localisation = Texte(s.Localisation, 200, "La localisation");
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await SynchroniserEquipement(i);
        await db.SaveChangesAsync();
        await Evenement(i, s.Date, TypeEvenementImmobilisation.Affectation, $"Affectation (précédemment : {anciens})" + (Texte(s.Motif, 300, "Le motif") is { } m ? $" — {m}" : ""),
            depot: s.DepotId, service: s.ServiceId, responsable: s.ResponsableId, localisation: i.Localisation);
        await tx.CommitAsync();
        return new { i.Id, i.Version };
    }

    /// <summary>
    /// Test de dépréciation (IAS 36 / NCT 5) : valeur recouvrable saisie. En dessous de la valeur nette, dépréciation ; au-dessus, reprise
    /// des dépréciations antérieures dans la limite de leur montant. La base amortissable future est ajustée.
    /// </summary>
    public async Task<object> Deprecier(int id, DepreciationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        if (i.Statut != StatutImmobilisation.EnService) throw new ErreurMetier("Seule une immobilisation en service se déprécie.");
        if (s.Date < i.DateMiseEnService) throw new ErreurMetier("Date antérieure à la mise en service.");
        if (await db.DotationsImmobilisation.AnyAsync(d => d.ImmobilisationId == id && d.Au >= s.Date))
            throw new ErreurMetier("Des dotations sont déjà comptabilisées après cette date : datez la dépréciation après la dernière dotation.");
        Positif(s.ValeurRecouvrable, "La valeur recouvrable");
        var p = (await Donnees(i))!;
        var vnc = ImmoCalculs.ValeurNette(p, s.Date.AddDays(-1));
        var ecart = A3(vnc - s.ValeurRecouvrable);
        if (ecart == 0) throw new ErreurMetier($"La valeur recouvrable est égale à la valeur nette ({vnc:N3}) : rien à comptabiliser.");
        var reprise = ecart < 0;
        var montant = reprise ? Math.Min(-ecart, i.CumulDepreciations) : ecart;
        if (montant <= 0) throw new ErreurMetier("La valeur recouvrable dépasse la valeur nette et aucune dépréciation antérieure n'est à reprendre.");
        var motif = Obligatoire(s.Motif, 300, "Le motif (indice de perte de valeur ou de reprise)");
        await using var tx = await db.Database.BeginTransactionAsync();
        var cat = i.Categorie!;
        var k = await ComptesDefaut();
        var dep = CompteDepreciation(cat);
        var ecr = reprise
            ? await Ecrire(s.Date, $"Reprise de dépréciation {i.Code} — {motif}", i.Code, [(dep, montant, 0, null), (k.ReprisesDepreciations, 0, montant, null)], $"IMD:{i.Id}:{DateTime.UtcNow.Ticks}", i.Id)
            : await Ecrire(s.Date, $"Dépréciation {i.Code} — {motif}", i.Code, [(k.DotationsDepreciations, montant, 0, null), (dep, 0, montant, null)], $"IMD:{i.Id}:{DateTime.UtcNow.Ticks}", i.Id);
        i.CumulDepreciations = A3(i.CumulDepreciations + (reprise ? -montant : montant));
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await Evenement(i, s.Date, reprise ? TypeEvenementImmobilisation.RepriseDepreciation : TypeEvenementImmobilisation.Depreciation,
            $"{(reprise ? "Reprise de dépréciation" : "Dépréciation")} : valeur nette {vnc:N3}, valeur recouvrable {s.ValeurRecouvrable:N3} — {motif}", montant, ecr);
        await tx.CommitAsync();
        return new { i.Id, i.Version, Montant = montant, Reprise = reprise };
    }

    /// <summary>Révision de la durée d'utilité ou de la valeur résiduelle (IAS 16.51) : prospective, à partir de la date.</summary>
    public async Task<object> Reviser(int id, RevisionPlanSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        if (i.Statut != StatutImmobilisation.EnService) throw new ErreurMetier("Seule une immobilisation en service se révise ; avant, modifiez la fiche.");
        if (i.Methode == MethodeAmortissement.NonAmortissable) throw new ErreurMetier("Immobilisation non amortissable.");
        if (s.Date <= i.DateMiseEnService) throw new ErreurMetier("Date postérieure à la mise en service attendue.");
        if (await db.DotationsImmobilisation.AnyAsync(d => d.ImmobilisationId == id && d.Au >= s.Date))
            throw new ErreurMetier("Des dotations sont déjà comptabilisées après cette date : la révision est prospective.");
        var ecoules = (s.Date.Year - i.DateMiseEnService!.Value.Year) * 12 + s.Date.Month - i.DateMiseEnService.Value.Month;
        if (i.Methode != MethodeAmortissement.UnitesOeuvre && s.DureeMois <= ecoules) throw new ErreurMetier($"La nouvelle durée totale doit dépasser la durée déjà écoulée ({ecoules} mois).");
        if (ImmoCalculs.Erreur(i.Methode, i.ValeurBrute, s.ValeurResiduelle, s.DureeMois, i.Coefficient, i.UnitesTotales ?? 1) is { } err) throw new ErreurMetier(err);
        var motif = Obligatoire(s.Motif, 300, "Le motif");
        await Evenement(i, s.Date, TypeEvenementImmobilisation.RevisionPlan,
            $"Révision du plan : durée {i.DureeMois} → {s.DureeMois} mois, valeur résiduelle {i.ValeurResiduelle:N3} → {s.ValeurResiduelle:N3} — {motif}",
            duree: s.DureeMois, residuelle: A3(s.ValeurResiduelle));
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        return new { i.Id, i.Version };
    }

    /// <summary>Dépense ultérieure capitalisée (IAS 16.13) : facture d'achat, ordre de travail amélioratif (production immobilisée) ou saisie.</summary>
    public async Task<object> AjouterCout(int id, AjoutCoutSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        if (i.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier("Immobilisation sortie.");
        if (i.DateMiseEnService != null && s.Date <= i.DateMiseEnService) throw new ErreurMetier("Une dépense capitalisée est datée après la mise en service.");
        if (i.DateMiseEnService != null && await db.DotationsImmobilisation.AnyAsync(d => d.ImmobilisationId == id && d.Au >= s.Date))
            throw new ErreurMetier("Des dotations sont déjà comptabilisées après cette date.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var cat = i.Categorie!;
        var el = new ElementCoutImmobilisation { Date = s.Date };
        int? ecr = null;
        if (s.OrdreTravailId is { } otId)
        {
            var ot = await db.OrdresTravail.AsNoTracking().FirstOrDefaultAsync(o => o.Id == otId) ?? throw new ErreurMetier("Ordre de travail introuvable.");
            if (ot.EquipementId != i.EquipementId) throw new ErreurMetier("Cet ordre de travail ne concerne pas l'équipement de cette immobilisation.");
            if (ot.Statut is not (StatutOrdreTravail.Termine or StatutOrdreTravail.Cloture)) throw new ErreurMetier("L'ordre de travail doit être terminé.");
            if (await db.ElementsCoutImmobilisation.AnyAsync(c => c.OrdreTravailId == otId)) throw new ErreurMetier("Cet ordre de travail est déjà immobilisé.");
            el.Origine = OrigineCout.OrdreTravail; el.OrdreTravailId = otId; el.Montant = A3(ot.CoutTotal);
            el.Libelle = SupervisionCalculs.Tronquer($"Ordre de travail {ot.Numero} : {ot.Titre}", 250);
            var k = await ComptesDefaut();
            ecr = await Ecrire(s.Date, $"Production immobilisée {i.Code} — {ot.Numero}", ot.Numero, [(cat.CompteImmobilisation, el.Montant, 0, null), (k.ProductionImmobilisee, 0, el.Montant, null)], $"IMP:{otId}", i.Id);
        }
        else if (s.LigneFactureAchatId is { } lid)
        {
            var l = await db.Set<LigneFactureAchat>().Include(x => x.Article).Include(x => x.CategorieCharge).FirstOrDefaultAsync(x => x.Id == lid) ?? throw new ErreurMetier("Ligne de facture introuvable.");
            var deja = await db.ElementsCoutImmobilisation.Where(e => e.LigneFactureAchatId == lid).SumAsync(e => (decimal?)e.Montant) ?? 0;
            var reste = A3(l.MontantHt - deja);
            if (reste <= 0) throw new ErreurMetier("Ligne déjà immobilisée.");
            el.Origine = OrigineCout.FactureAchat; el.LigneFactureAchatId = lid; el.FactureAchatId = l.FactureAchatId; el.Montant = s.Montant > 0 ? Math.Min(A3(s.Montant), reste) : reste;
            el.Libelle = SupervisionCalculs.Tronquer(Texte(s.Libelle, 250, "Le libellé") ?? l.Designation, 250);
            if (await db.Ecritures.AnyAsync(e => e.CleSource == $"FA:{l.FactureAchatId}"))
            {
                var compte = await compta.CompteLigneAchat(l, await compta.Comptes());
                if (compte != cat.CompteImmobilisation)
                    ecr = await Ecrire(s.Date, $"Immobilisation {i.Code} — reclassement dépense", i.Code, [(cat.CompteImmobilisation, el.Montant, 0, null), (compte, 0, el.Montant, null)], $"IMR:{i.Id}:{lid}", i.Id);
            }
        }
        else if (s.ArticleId is { } artId && s.DepotStockId is { } dep)
        {
            var (montant, libelle) = await PreleverStock(i, artId, dep, s.Quantite, s.LotId, s.Series, s.Date, $"Dépense capitalisée sur {i.Code}");
            el.Origine = OrigineCout.Stock; el.ArticleId = artId; el.DepotStockId = dep; el.QuantiteStock = s.Quantite; el.Montant = montant;
            el.Libelle = SupervisionCalculs.Tronquer(Texte(s.Libelle, 250, "Le libellé") ?? libelle, 250);
            var k = await ComptesDefaut();
            ecr = await Ecrire(s.Date, $"Immobilisation {i.Code} — prélèvement en stock", i.Code, [(cat.CompteImmobilisation, el.Montant, 0, null), (k.ProductionImmobilisee, 0, el.Montant, null)],
                $"IMK:{i.Id}:{DateTime.UtcNow.Ticks}", i.Id);
        }
        else
        {
            Positif(s.Montant, "Le montant", true);
            el.Origine = OrigineCout.Saisie; el.Montant = A3(s.Montant); el.Libelle = Obligatoire(s.Libelle, 250, "Le libellé");
        }
        el.EcritureId = ecr;
        i.Couts.Add(el);
        Recalculer(i);
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        if (i.Statut == StatutImmobilisation.EnService)
            await Evenement(i, s.Date, TypeEvenementImmobilisation.AjoutCout, $"Dépense capitalisée : {el.Libelle}", el.Montant, ecr);
        await SynchroniserEquipement(i);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { i.Id, i.Version, i.ValeurBrute };
    }

    // ───────────── Dotations ─────────────

    record Calcul(Immobilisation I, decimal Montant);

    async Task<List<Calcul>> Calculer(DateOnly au)
    {
        var ids = await acces.Depots();
        var liste = await db.Immobilisations.Include(i => i.Categorie).Include(i => i.Couts)
            .Where(i => i.Statut == StatutImmobilisation.EnService && i.DateMiseEnService <= au && Amortissables.Contains(i.Methode) && (ids == null || ids.Contains(i.DepotId)))
            .OrderBy(i => i.Code).ToListAsync();
        var evs = (await db.EvenementsImmobilisation.AsNoTracking().Where(e => liste.Select(i => i.Id).Contains(e.ImmobilisationId)).ToListAsync())
            .GroupBy(e => e.ImmobilisationId).ToDictionary(g => g.Key, g => g.ToList());
        var r = new List<Calcul>();
        foreach (var i in liste)
        {
            var p = await Donnees(i, evs.GetValueOrDefault(i.Id) ?? []);
            var m = p == null ? 0 : A3(ImmoCalculs.Dotation(p, au, i.CumulAmortissements));
            if (m > 0) r.Add(new(i, m));
        }
        return r;
    }

    public async Task<object> Dotations()
    {
        await Autoriser(ActionDroit.Lire);
        return await db.LotsDotations.AsNoTracking().OrderByDescending(l => l.Au).ThenByDescending(l => l.Id).Take(200).Select(l => new
        {
            l.Id, l.Numero, l.Du, l.Au, l.Total, l.Nombre, l.EcritureId, l.CreeLe, l.CreePar,
            Ecriture = db.Ecritures.Where(e => e.Id == l.EcritureId).Select(e => new { e.Numero, Statut = e.Statut.ToString() }).FirstOrDefault(),
        }).ToListAsync();
    }

    /// <summary>Aperçu des dotations à une date, par catégorie et par bien.</summary>
    public async Task<object> ApercuDotations(DateOnly au)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await Calculer(au);
        return new
        {
            Au = au, Total = c.Sum(x => x.Montant), Nombre = c.Count,
            Categories = c.GroupBy(x => x.I.Categorie!.Libelle).Select(g => new { Categorie = g.Key, Nombre = g.Count(), Montant = g.Sum(x => x.Montant) }).OrderBy(x => x.Categorie),
            Lignes = c.Take(500).Select(x => new { x.I.Id, x.I.Code, x.I.Designation, Categorie = x.I.Categorie!.Libelle, Deja = x.I.CumulAmortissements, x.Montant }),
        };
    }

    /// <summary>Génère les dotations jusqu'à une date (fin de mois ou d'exercice) : une écriture d'opérations diverses par lot.</summary>
    public async Task<object> GenererDotations(GenerationDotationsSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        if (s.Au > DateOnly.FromDateTime(DateTime.Today).AddYears(1)) throw new ErreurMetier("Date trop lointaine.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Calculer(s.Au);
        if (c.Count == 0) throw new ErreurMetier("Aucune dotation à comptabiliser à cette date : tout est déjà amorti jusque-là.");
        var precedent = await db.LotsDotations.Where(l => l.Au < s.Au).MaxAsync(l => (DateOnly?)l.Au);
        var lot = new LotDotations
        {
            Numero = await sequences.Suivant("DOT", s.Au), Du = precedent?.AddDays(1) ?? c.Min(x => x.I.DateMiseEnService!.Value), Au = s.Au,
            Total = c.Sum(x => x.Montant), Nombre = c.Count, CreePar = acces.Login,
        };
        db.LotsDotations.Add(lot);
        await db.SaveChangesAsync();
        var k = await ComptesDefaut();
        foreach (var x in c)
        {
            db.DotationsImmobilisation.Add(new DotationImmobilisation { ImmobilisationId = x.I.Id, LotDotationsId = lot.Id, Au = s.Au, Montant = x.Montant });
            x.I.CumulAmortissements = A3(x.I.CumulAmortissements + x.Montant);
        }
        var lignes = c.GroupBy(x => (Dot: string.IsNullOrWhiteSpace(x.I.Categorie!.CompteDotation) ? k.Dotations : x.I.Categorie.CompteDotation!, Amort: x.I.Categorie.CompteAmortissement, x.I.Categorie.Libelle))
            .SelectMany(g => new[] { (g.Key.Dot, g.Sum(x => x.Montant), 0m, (string?)$"Dotation {g.Key.Libelle}"), (g.Key.Amort, 0m, g.Sum(x => x.Montant), (string?)$"Amortissements {g.Key.Libelle}") }).ToList();
        lot.EcritureId = await Ecrire(s.Au, $"Dotations aux amortissements au {s.Au:dd/MM/yyyy} ({lot.Numero})", lot.Numero, lignes, $"DOT:{lot.Id}", lot.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { lot.Id, lot.Numero, lot.Total, lot.Nombre, lot.EcritureId };
    }

    /// <summary>Annule le dernier lot (écriture en brouillard seulement).</summary>
    public async Task<object> AnnulerDotations(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var lot = await db.LotsDotations.FirstOrDefaultAsync(l => l.Id == id) ?? throw new ErreurMetier("Lot introuvable.");
        if (await db.LotsDotations.AnyAsync(l => l.Au > lot.Au || (l.Au == lot.Au && l.Id > lot.Id))) throw new ErreurMetier("Annulez d'abord les lots plus récents.");
        var dots = await db.DotationsImmobilisation.Where(d => d.LotDotationsId == id).ToListAsync();
        var ids = dots.Select(d => d.ImmobilisationId).ToList();
        if (await db.Immobilisations.AnyAsync(i => ids.Contains(i.Id) && i.Statut == StatutImmobilisation.Sortie))
            throw new ErreurMetier("Des biens de ce lot sont sortis depuis : annulez d'abord leur sortie.");
        if (await db.EvenementsImmobilisation.AnyAsync(e => ids.Contains(e.ImmobilisationId) && e.CreeLe > lot.CreeLe
                && (e.Type == TypeEvenementImmobilisation.Depreciation || e.Type == TypeEvenementImmobilisation.RepriseDepreciation || e.Type == TypeEvenementImmobilisation.RevisionPlan)))
            throw new ErreurMetier("Des dépréciations ou révisions ont été saisies après ce lot : il ne peut plus être annulé.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await SupprimerEcriture(lot.EcritureId, $"dotations {lot.Numero}");
        foreach (var i in await db.Immobilisations.Where(i => ids.Contains(i.Id)).ToListAsync())
            i.CumulAmortissements = A3(i.CumulAmortissements - dots.Where(d => d.ImmobilisationId == i.Id).Sum(d => d.Montant));
        db.DotationsImmobilisation.RemoveRange(dots);
        db.LotsDotations.Remove(lot);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Id = id };
    }

    // ───────────── Sortie ─────────────

    /// <summary>
    /// Sortie (IAS 16.67-72) : dotation complémentaire jusqu'à la date de sortie, décomptabilisation (brut, amortissements, dépréciations),
    /// résultat net de cession (plus-value en produit, moins-value en charge). L'équipement GMAO rattaché est réformé.
    /// </summary>
    public async Task<object> Sortir(int id, SortieImmoSaisie s)
    {
        await Autoriser(ActionDroit.Supprimer);
        var i = await Fiche(id);
        Version(s.Version, i.Version);
        await using var tx = await db.Database.BeginTransactionAsync();
        var r = await SortirInterne(i, s, reformerEquipement: true);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return r;
    }

    async Task<object> SortirInterne(Immobilisation i, SortieImmoSaisie s, bool reformerEquipement)
    {
        if (i.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier("Immobilisation déjà sortie.");
        if (s.Date < i.DateAcquisition) throw new ErreurMetier("La sortie ne peut pas précéder l'acquisition.");
        if (await db.Immobilisations.AnyAsync(x => x.ParentId == i.Id && x.Statut != StatutImmobilisation.Sortie))
            throw new ErreurMetier("Sortez d'abord ses composants.");
        var derniere = await db.DotationsImmobilisation.Where(d => d.ImmobilisationId == i.Id).MaxAsync(d => (DateOnly?)d.Au);
        if (derniere != null && s.Date < derniere) throw new ErreurMetier($"Des dotations sont comptabilisées jusqu'au {derniere:dd/MM/yyyy} : la sortie se date après.");
        Positif(s.Prix, "Le prix de cession");
        if (s.Type != TypeSortie.Cession && s.Prix > 0) throw new ErreurMetier("Un prix ne se saisit que pour une cession.");
        if (s.Type == TypeSortie.Cession && s.AcheteurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.AcheteurId)) throw new ErreurMetier("Acheteur introuvable.");
        var motif = Obligatoire(s.Motif, 500, "Le motif de sortie");
        var cat = i.Categorie ?? await db.CategoriesImmobilisation.FirstAsync(c => c.Id == i.CategorieId);
        var k = await ComptesDefaut();
        // Dotation complémentaire jusqu'à la date de sortie
        decimal complement = 0;
        if (i.Statut == StatutImmobilisation.EnService && Amortissables.Contains(i.Methode))
        {
            var p = await Donnees(i);
            complement = p == null ? 0 : A3(ImmoCalculs.Dotation(p, s.Date, i.CumulAmortissements));
        }
        var calc = ImmoCalculs.Sortie(i.ValeurBrute, i.CumulAmortissements + complement, i.CumulDepreciations, s.Type == TypeSortie.Cession ? s.Prix : 0);
        var lib = $"Sortie {i.Code} — {(s.Type == TypeSortie.Cession ? "cession" : s.Type == TypeSortie.MiseAuRebut ? "mise au rebut" : "perte ou vol")} — {motif}";
        var dot = string.IsNullOrWhiteSpace(cat.CompteDotation) ? k.Dotations : cat.CompteDotation!;
        var lignes = new List<(string, decimal, decimal, string?)>
        {
            (dot, complement, 0, "Dotation complémentaire de sortie"), (cat.CompteAmortissement, 0, complement, "Dotation complémentaire de sortie"),
            (cat.CompteAmortissement, calc.Amortissements, 0, "Amortissements cumulés"), (CompteDepreciation(cat), calc.Depreciations, 0, "Dépréciations cumulées"),
            (cat.CompteImmobilisation, 0, calc.Brut, "Valeur brute"), (k.CreancesCessions, calc.Prix, 0, "Prix de cession"),
        };
        if (calc.Resultat > 0) lignes.Add((k.ProduitsCessions, 0, calc.Resultat, "Plus-value nette de cession"));
        if (calc.Resultat < 0) lignes.Add((k.ChargesCessions, -calc.Resultat, 0, s.Type == TypeSortie.Cession ? "Moins-value nette de cession" : "Valeur nette sortie"));
        var ecr = await Ecrire(s.Date, lib, i.Code, lignes, $"IMS:{i.Id}", i.Id);
        if (complement > 0)
        {
            db.DotationsImmobilisation.Add(new DotationImmobilisation { ImmobilisationId = i.Id, Au = s.Date, Montant = complement, Sortie = true });
            i.CumulAmortissements = A3(i.CumulAmortissements + complement);
        }
        i.Statut = StatutImmobilisation.Sortie; i.DateSortie = s.Date; i.TypeSortie = s.Type; i.PrixCession = calc.Prix; i.AcheteurId = s.Type == TypeSortie.Cession ? s.AcheteurId : null;
        i.MotifSortie = motif; i.ValeurNetteSortie = calc.ValeurNette; i.ResultatSortie = calc.Resultat; i.EcritureSortieId = ecr;
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await Evenement(i, s.Date, TypeEvenementImmobilisation.Sortie, $"{lib} : valeur nette {calc.ValeurNette:N3}, résultat {calc.Resultat:N3}", calc.Prix, ecr);
        if (reformerEquipement && i.EquipementId is { } eqId)
        {
            var e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == eqId);
            if (e != null && e.Statut != StatutEquipement.Reforme)
            {
                var ouverts = await db.OrdresTravail.AnyAsync(o => o.EquipementId == eqId && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
                    || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces || o.Statut == StatutOrdreTravail.Termine));
                if (ouverts) throw new ErreurMetier("L'équipement GMAO rattaché a des ordres de travail ouverts : clôturez-les ou annulez-les avant la sortie.");
                e.Statut = StatutEquipement.Reforme; e.DateReforme = s.Date; e.MotifReforme = $"Sortie de l'immobilisation {i.Code} : {motif}"; e.ValeurCession = calc.Prix;
                e.Version++; e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
                foreach (var pl in await db.PlansMaintenance.Where(x => x.EquipementId == eqId && x.Actif).ToListAsync()) { pl.Actif = false; pl.Version++; }
                foreach (var d in await db.DemandesIntervention.Where(x => x.EquipementId == eqId && x.Statut == StatutDemandeIntervention.Nouvelle).ToListAsync())
                { d.Statut = StatutDemandeIntervention.Annulee; d.MotifRejet = "Équipement réformé"; d.TraiteeLe = DateTime.UtcNow; d.TraiteePar = acces.Login; }
            }
        }
        return new { i.Id, i.Version, calc.ValeurNette, calc.Resultat, Complement = complement, EcritureId = ecr };
    }

    /// <summary>Réforme d'un équipement GMAO immobilisé : la sortie de l'immobilisation suit (droit de sortie des immobilisations exigé).</summary>
    public async Task SortieDepuisReforme(int equipementId, DateOnly date, decimal? valeurCession, string motif, TypeSortie? type = null, int? acheteurId = null)
    {
        var i = await db.Immobilisations.Include(x => x.Categorie).Include(x => x.Couts).FirstOrDefaultAsync(x => x.EquipementId == equipementId && x.Statut != StatutImmobilisation.Sortie);
        if (i == null) return;
        if (!await db.Parametres.AsNoTracking().Select(p => p.ImmoActive).FirstAsync()) return;
        if (!await droits.Peut(Modules.Immobilisations, ActionDroit.Supprimer))
            throw new ErreurMetier($"Cet équipement est l'immobilisation {i.Code} : sa réforme entraîne une sortie comptable, réservée aux personnes qui ont le droit de sortie des immobilisations.");
        await SortirInterne(i, new SortieImmoSaisie(date, type ?? (valeurCession > 0 ? TypeSortie.Cession : TypeSortie.MiseAuRebut), valeurCession ?? 0, acheteurId, $"Réforme : {motif}", 0), reformerEquipement: false);
    }

    /// <summary>Annule une sortie dont l'écriture est encore en brouillard.</summary>
    public async Task<object> AnnulerSortie(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var i = await Fiche(id);
        if (i.Statut != StatutImmobilisation.Sortie) throw new ErreurMetier("Cette immobilisation n'est pas sortie.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await SupprimerEcriture(i.EcritureSortieId, "sortie");
        var comp = await db.DotationsImmobilisation.Where(d => d.ImmobilisationId == id && d.Sortie).ToListAsync();
        i.CumulAmortissements = A3(i.CumulAmortissements - comp.Sum(d => d.Montant));
        db.DotationsImmobilisation.RemoveRange(comp);
        i.Statut = i.DateMiseEnService == null ? StatutImmobilisation.EnCours : StatutImmobilisation.EnService;
        var date = i.DateSortie!.Value;
        i.DateSortie = null; i.TypeSortie = null; i.PrixCession = null; i.AcheteurId = null; i.MotifSortie = null; i.ValeurNetteSortie = null; i.ResultatSortie = null; i.EcritureSortieId = null;
        i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
        await db.SaveChangesAsync();
        await Evenement(i, date, TypeEvenementImmobilisation.AnnulationSortie, "Annulation de la sortie (l'équipement GMAO éventuellement réformé reste à remettre en service dans la GMAO)");
        await tx.CommitAsync();
        return new { i.Id, i.Version };
    }

    // ───────────── Lien GMAO ─────────────

    /// <summary>Résumé comptable affiché sur la fiche de l'équipement GMAO.</summary>
    public async Task<object> ParEquipement(int equipementId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ImmoActive || !await droits.Peut(Modules.Immobilisations, ActionDroit.Lire)) return new { Actif = false, Immobilisation = (object?)null };
        return new { Actif = true, Peut = await droits.Peut(Modules.Immobilisations, ActionDroit.Creer), Immobilisation = await db.Immobilisations.AsNoTracking().Where(i => i.EquipementId == equipementId).Select(i => new
        {
            i.Id, i.Code, Statut = i.Statut.ToString(), i.ValeurBrute, i.CumulAmortissements, i.CumulDepreciations, Vnc = i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations,
            i.DateMiseEnService, Methode = i.Methode.ToString(), i.DureeMois, Categorie = i.Categorie!.Libelle, i.Version,
            Capitalise = db.ElementsCoutImmobilisation.Where(c => c.ImmobilisationId == i.Id && c.OrdreTravailId != null).Select(c => c.OrdreTravailId).ToList(),
        }).FirstOrDefaultAsync() };
    }

    // ───────────── Inventaire physique ─────────────

    public async Task<object> Inventaires()
    {
        await Autoriser(ActionDroit.Lire);
        return await db.InventairesImmobilisations.AsNoTracking().OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(200).Select(x => new
        {
            x.Id, x.Numero, x.Date, x.Libelle, Statut = x.Statut.ToString(), Site = db.Depots.Where(d => d.Id == x.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            Service = db.Set<ServiceRh>().Where(s => s.Id == x.ServiceId).Select(s => s.Libelle).FirstOrDefault(),
            Total = x.Lignes.Count, Verifiees = x.Lignes.Count(l => l.Constat != ConstatInventaire.NonVerifie), Ecarts = x.Lignes.Count(l => l.Constat != ConstatInventaire.NonVerifie && l.Constat != ConstatInventaire.Present),
        }).ToListAsync();
    }

    public async Task<object> CreerInventaire(InventaireImmoSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        if (s.DepotId != null) await VerifierDepot(s.DepotId.Value);
        var biens = await (await Visibles()).Where(i => i.Statut != StatutImmobilisation.Sortie && (s.DepotId == null || i.DepotId == s.DepotId) && (s.ServiceId == null || i.ServiceId == s.ServiceId))
            .Select(i => i.Id).ToListAsync();
        if (biens.Count == 0) throw new ErreurMetier("Aucune immobilisation dans ce périmètre.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var inv = new InventaireImmobilisations
        {
            Numero = await sequences.Suivant("INI", s.Date), Date = s.Date, Libelle = Texte(s.Libelle, 200, "Le libellé") ?? $"Inventaire du {s.Date:dd/MM/yyyy}",
            DepotId = s.DepotId, ServiceId = s.ServiceId, CreePar = acces.Login,
            Lignes = biens.Select(b => new LigneInventaireImmobilisation { ImmobilisationId = b }).ToList(),
        };
        db.InventairesImmobilisations.Add(inv);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { inv.Id, inv.Numero };
    }

    public async Task<object> Inventaire(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var inv = await db.InventairesImmobilisations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Inventaire introuvable.");
        var lignes = await db.LignesInventaireImmobilisation.AsNoTracking().Where(l => l.InventaireImmobilisationsId == id).OrderBy(l => l.Immobilisation!.Code).Select(l => new
        {
            l.Id, l.ImmobilisationId, l.Immobilisation!.Code, l.Immobilisation.Designation, l.Immobilisation.NumeroSerie,
            Site = db.Depots.Where(d => d.Id == l.Immobilisation.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            Service = db.Set<ServiceRh>().Where(s => s.Id == l.Immobilisation.ServiceId).Select(s => s.Libelle).FirstOrDefault(),
            l.Immobilisation.Localisation, Constat = l.Constat.ToString(), l.DepotConstateId, l.ServiceConstateId, l.LocalisationConstatee, l.Commentaire, l.VerifieLe, l.VerifiePar,
        }).ToListAsync();
        return new
        {
            inv.Id, inv.Numero, inv.Date, inv.Libelle, Statut = inv.Statut.ToString(), inv.DepotId, inv.ServiceId, inv.ClotureLe, inv.CloturePar, Lignes = lignes,
        };
    }

    /// <summary>Constat sur une ligne, ou par code scanné (étiquette) : un bien hors périmètre est ajouté comme « déplacé ».</summary>
    public async Task<object> Constater(int id, ConstatSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var inv = await db.InventairesImmobilisations.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Inventaire introuvable.");
        if (inv.Statut == StatutInventaireImmo.Cloture) throw new ErreurMetier("Inventaire clôturé.");
        LigneInventaireImmobilisation? l;
        var constat = s.Constat;
        if (s.LigneId != null) l = inv.Lignes.FirstOrDefault(x => x.Id == s.LigneId) ?? throw new ErreurMetier("Ligne introuvable.");
        else
        {
            var code = Obligatoire(s.Code, 60, "Le code");
            var b = await (await Visibles()).AsNoTracking().FirstOrDefaultAsync(i => i.Code == code || i.NumeroSerie == code) ?? throw new ErreurMetier($"Aucune immobilisation « {code} ».");
            if (b.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier($"{b.Code} est sortie du registre le {b.DateSortie:dd/MM/yyyy}.");
            l = inv.Lignes.FirstOrDefault(x => x.ImmobilisationId == b.Id);
            if (l == null)
            {
                l = new LigneInventaireImmobilisation { ImmobilisationId = b.Id };
                inv.Lignes.Add(l);
                if (constat == ConstatInventaire.Present) constat = ConstatInventaire.Deplace;
            }
        }
        l.Constat = constat; l.DepotConstateId = s.DepotConstateId ?? (constat == ConstatInventaire.Deplace ? inv.DepotId : null); l.ServiceConstateId = s.ServiceConstateId ?? (constat == ConstatInventaire.Deplace ? inv.ServiceId : null);
        l.LocalisationConstatee = Texte(s.LocalisationConstatee, 200, "L'emplacement constaté"); l.Commentaire = Texte(s.Commentaire, 500, "Le commentaire");
        l.VerifieLe = DateTime.UtcNow; l.VerifiePar = acces.Login;
        await db.SaveChangesAsync();
        return new { l.Id, Constat = l.Constat.ToString(), l.ImmobilisationId };
    }

    /// <summary>Clôture : les biens « déplacés » prennent l'affectation constatée ; chaque constat est historisé sur la fiche.</summary>
    public async Task<object> CloturerInventaire(int id, bool appliquerDeplacements)
    {
        await Autoriser(ActionDroit.Modifier);
        var inv = await db.InventairesImmobilisations.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Inventaire introuvable.");
        if (inv.Statut == StatutInventaireImmo.Cloture) throw new ErreurMetier("Inventaire déjà clôturé.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var deplaces = 0;
        foreach (var l in inv.Lignes.Where(l => l.Constat != ConstatInventaire.NonVerifie))
        {
            var i = await db.Immobilisations.FirstAsync(x => x.Id == l.ImmobilisationId);
            var lib = l.Constat switch
            {
                ConstatInventaire.Present => "présent", ConstatInventaire.Deplace => "trouvé ailleurs", ConstatInventaire.Absent => "absent (à rechercher ou à sortir)", _ => "endommagé",
            };
            if (appliquerDeplacements && l.Constat == ConstatInventaire.Deplace && i.Statut != StatutImmobilisation.Sortie && (l.DepotConstateId != null || l.LocalisationConstatee != null))
            {
                i.DepotId = l.DepotConstateId ?? i.DepotId; i.ServiceId = l.ServiceConstateId ?? i.ServiceId; i.Localisation = l.LocalisationConstatee ?? i.Localisation;
                i.Version++; i.ModifieLe = DateTime.UtcNow; i.ModifiePar = acces.Login;
                await SynchroniserEquipement(i);
                deplaces++;
            }
            await Evenement(i, inv.Date, TypeEvenementImmobilisation.Inventaire, $"Inventaire {inv.Numero} : {lib}" + (l.Commentaire is { } c ? $" — {c}" : ""),
                depot: l.Constat == ConstatInventaire.Deplace ? i.DepotId : null, localisation: l.LocalisationConstatee);
        }
        inv.Statut = StatutInventaireImmo.Cloture; inv.ClotureLe = DateTime.UtcNow; inv.CloturePar = acces.Login;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new
        {
            inv.Id, Deplaces = deplaces, NonVerifies = inv.Lignes.Count(l => l.Constat == ConstatInventaire.NonVerifie),
            Absents = inv.Lignes.Count(l => l.Constat == ConstatInventaire.Absent), Endommages = inv.Lignes.Count(l => l.Constat == ConstatInventaire.Endommage),
        };
    }

    // ───────────── États ─────────────

    /// <summary>
    /// Tableau des immobilisations et des amortissements (NC 01 notes ; IAS 16.73) : brut, amortissements, dépréciations au début et à la fin,
    /// acquisitions, sorties et dotations de la période, par catégorie.
    /// </summary>
    public async Task<object> Tableau(DateOnly du, DateOnly au)
    {
        await Autoriser(ActionDroit.Lire);
        if (au < du) throw new ErreurMetier("Période invalide.");
        var veille = du.AddDays(-1);
        var biens = await (await Visibles()).AsNoTracking().Include(i => i.Categorie).Include(i => i.Couts).Where(i => i.DateAcquisition <= au && (i.DateSortie == null || i.DateSortie >= du)).ToListAsync();
        var ids = biens.Select(b => b.Id).ToList();
        var dots = (await db.DotationsImmobilisation.AsNoTracking().Where(d => ids.Contains(d.ImmobilisationId)).ToListAsync()).GroupBy(d => d.ImmobilisationId).ToDictionary(g => g.Key, g => g.ToList());
        var deps = (await db.EvenementsImmobilisation.AsNoTracking().Where(e => ids.Contains(e.ImmobilisationId)
            && (e.Type == TypeEvenementImmobilisation.Depreciation || e.Type == TypeEvenementImmobilisation.RepriseDepreciation)).ToListAsync())
            .GroupBy(e => e.ImmobilisationId).ToDictionary(g => g.Key, g => g.ToList());
        bool Present(Immobilisation i, DateOnly d) => i.DateAcquisition <= d && (i.DateSortie == null || i.DateSortie > d);
        decimal Brut(Immobilisation i, DateOnly d) => Present(i, d) ? i.Couts.Where(c => c.Date <= d).Sum(c => c.Montant) : 0;
        decimal Amort(Immobilisation i, DateOnly d) => !Present(i, d) ? 0 : (i.DateReprise != null && i.DateReprise <= d ? i.AmortissementsAnterieurs : 0)
            + (dots.GetValueOrDefault(i.Id) ?? []).Where(x => x.Au <= d).Sum(x => x.Montant);
        decimal Dep(Immobilisation i, DateOnly d) => !Present(i, d) ? 0 : (deps.GetValueOrDefault(i.Id) ?? []).Where(x => x.Date <= d)
            .Sum(x => x.Type == TypeEvenementImmobilisation.Depreciation ? x.Montant ?? 0 : -(x.Montant ?? 0));
        var lignes = biens.GroupBy(b => b.Categorie!).OrderBy(g => g.Key.CompteImmobilisation).Select(g =>
        {
            var sorties = g.Where(i => i.DateSortie != null && i.DateSortie >= du && i.DateSortie <= au).ToList();
            var r = new
            {
                Categorie = g.Key.Libelle, Compte = g.Key.CompteImmobilisation,
                BrutDebut = A3(g.Sum(i => Brut(i, veille))),
                Acquisitions = A3(g.Sum(i => i.Couts.Where(c => c.Date >= du && c.Date <= au).Sum(c => c.Montant))),
                Sorties = A3(sorties.Sum(i => i.Couts.Where(c => c.Date <= i.DateSortie).Sum(c => c.Montant))),
                BrutFin = A3(g.Sum(i => Brut(i, au))),
                AmortDebut = A3(g.Sum(i => Amort(i, veille))),
                Dotations = A3(g.Sum(i => (dots.GetValueOrDefault(i.Id) ?? []).Where(x => x.Au >= du && x.Au <= au).Sum(x => x.Montant)
                    + (i.DateReprise != null && i.DateReprise >= du && i.DateReprise <= au ? i.AmortissementsAnterieurs : 0))),
                AmortSorties = A3(sorties.Sum(i => i.AmortissementsAnterieurs * (i.DateReprise != null ? 1 : 0) + (dots.GetValueOrDefault(i.Id) ?? []).Where(x => x.Au <= i.DateSortie).Sum(x => x.Montant))),
                AmortFin = A3(g.Sum(i => Amort(i, au))),
                DepDebut = A3(g.Sum(i => Dep(i, veille))), DepFin = A3(g.Sum(i => Dep(i, au))),
                ResultatSorties = A3(sorties.Sum(i => i.ResultatSortie ?? 0)),
            };
            return new { r.Categorie, r.Compte, r.BrutDebut, r.Acquisitions, r.Sorties, r.BrutFin, r.AmortDebut, r.Dotations, r.AmortSorties, r.AmortFin, r.DepDebut, r.DepFin,
                VncDebut = A3(r.BrutDebut - r.AmortDebut - r.DepDebut), VncFin = A3(r.BrutFin - r.AmortFin - r.DepFin), r.ResultatSorties };
        }).ToList();
        return new { Du = du, Au = au, Lignes = lignes };
    }

    public async Task<object> TableauDeBord()
    {
        await Autoriser(ActionDroit.Lire);
        var v = (await Visibles()).AsNoTracking();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var debutAn = new DateOnly(auj.Year, 1, 1);
        var actifs = v.Where(i => i.Statut != StatutImmobilisation.Sortie);
        var parCat = await actifs.GroupBy(i => i.Categorie!.Libelle).Select(g => new
        {
            Categorie = g.Key, Nombre = g.Count(), Brut = g.Sum(i => i.ValeurBrute), Amortissements = g.Sum(i => i.CumulAmortissements),
            Depreciations = g.Sum(i => i.CumulDepreciations), Vnc = g.Sum(i => i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations),
        }).OrderByDescending(x => x.Brut).ToListAsync();
        var ids = await v.Select(i => i.Id).ToListAsync();
        var dotAn = await db.DotationsImmobilisation.Where(d => ids.Contains(d.ImmobilisationId) && d.Au >= debutAn).SumAsync(d => (decimal?)d.Montant) ?? 0;
        var finAn = new DateOnly(auj.Year, 12, 31);
        var prev = await Calculer(finAn);
        return new
        {
            EnService = await v.CountAsync(i => i.Statut == StatutImmobilisation.EnService),
            EnCours = await v.CountAsync(i => i.Statut == StatutImmobilisation.EnCours),
            Brut = parCat.Sum(x => x.Brut), Amortissements = parCat.Sum(x => x.Amortissements), Depreciations = parCat.Sum(x => x.Depreciations), Vnc = parCat.Sum(x => x.Vnc),
            DotationsExercice = dotAn, DotationsRestantes = prev.Where(x => ids.Contains(x.I.Id)).Sum(x => x.Montant),
            DernierLot = await db.LotsDotations.MaxAsync(l => (DateOnly?)l.Au),
            TotalementAmorties = await actifs.CountAsync(i => i.Statut == StatutImmobilisation.EnService && i.Methode != MethodeAmortissement.NonAmortissable
                && i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations <= i.ValeurResiduelle),
            SortiesAnnee = await v.Where(i => i.Statut == StatutImmobilisation.Sortie && i.DateSortie >= debutAn).GroupBy(_ => 1)
                .Select(g => new { Nombre = g.Count(), Prix = g.Sum(i => i.PrixCession ?? 0), Resultat = g.Sum(i => i.ResultatSortie ?? 0) }).FirstOrDefaultAsync(),
            GarantiesProches = await actifs.Where(i => i.FinGarantie != null && i.FinGarantie >= auj && i.FinGarantie <= auj.AddDays(60))
                .OrderBy(i => i.FinGarantie).Take(10).Select(i => new { i.Id, i.Code, i.Designation, i.FinGarantie }).ToListAsync(),
            SansEquipement = await actifs.CountAsync(i => i.EquipementId == null && i.Categorie!.Nature == NatureImmobilisation.Corporelle && i.Methode != MethodeAmortissement.NonAmortissable),
            InventairesOuverts = await db.InventairesImmobilisations.CountAsync(x => x.Statut == StatutInventaireImmo.EnCours),
            Categories = parCat,
        };
    }

    /// <summary>Étiquettes d'identification (code, désignation, site) pour un lot de biens.</summary>
    public async Task<object> Etiquettes(List<int> ids)
    {
        await Autoriser(ActionDroit.Lire);
        if (ids.Count > 1000) throw new ErreurMetier("1 000 étiquettes au plus.");
        return await (await Visibles()).AsNoTracking().Where(i => ids.Contains(i.Id)).OrderBy(i => i.Code).Select(i => new
        {
            i.Id, i.Code, i.Designation, i.NumeroSerie, i.DateMiseEnService, Site = db.Depots.Where(d => d.Id == i.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            Service = db.Set<ServiceRh>().Where(s => s.Id == i.ServiceId).Select(s => s.Libelle).FirstOrDefault(), i.Localisation,
        }).ToListAsync();
    }
}
