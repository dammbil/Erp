using Erp.Api.Data;
using Erp.Api.Services.Reprise;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Bilan d'un import Excel (ou de sa vérification sans enregistrement) : compteurs et anomalies par ligne.</summary>
public record ResultatImportExcel(bool Simulation, string Feuille, int Lignes, int Crees, int MisAJour, int Ignores, List<string> Anomalies);

/// <summary>
/// Listes de l'ERP en classeur Excel, dans les deux sens : registre des immobilisations, véhicules du parc automobile et
/// équipements de la GMAO. L'export et le modèle ont les mêmes colonnes, de sorte qu'un export modifié dans Excel se réimporte tel quel.
/// L'import passe par les services de chaque module (mêmes contrôles qu'à la saisie), ligne par ligne : une ligne refusée
/// n'empêche pas les autres. La vérification lit le fichier et résout les références sans rien enregistrer.
/// </summary>
public class ExcelGestion(ErpDbContext db, Droits droits, AccesDepots acces, ImmobilisationService immo, GmaoService gmao, ParcService parc)
{
    public const string TypeXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    static ColonneModele C(string e, string f = "texte", double l = 16, bool o = false, string? a = null, params string[] al) => new(e, f, l, o, a, al);

    // ───────────── Libellés des valeurs (export, et reconnus à l'import avec le nom technique) ─────────────

    static readonly Dictionary<ModeAcquisition, string> Modes = new()
    {
        [ModeAcquisition.Achat] = "Achat", [ModeAcquisition.ProductionPropre] = "Production immobilisée", [ModeAcquisition.Apport] = "Apport",
        [ModeAcquisition.Don] = "Don", [ModeAcquisition.Reprise] = "Reprise", [ModeAcquisition.LocationFinancement] = "Location-financement",
    };
    static readonly Dictionary<MethodeAmortissement, string> Methodes = new()
    {
        [MethodeAmortissement.Lineaire] = "Linéaire", [MethodeAmortissement.Degressif] = "Dégressif",
        [MethodeAmortissement.UnitesOeuvre] = "Unités d'œuvre", [MethodeAmortissement.NonAmortissable] = "Non amortissable",
    };
    static readonly Dictionary<StatutImmobilisation, string> StatutsImmo = new()
        { [StatutImmobilisation.EnCours] = "En cours", [StatutImmobilisation.EnService] = "En service", [StatutImmobilisation.Sortie] = "Sortie" };
    static readonly Dictionary<TypeSortie, string> Sorties = new()
        { [TypeSortie.Cession] = "Cession", [TypeSortie.MiseAuRebut] = "Mise au rebut", [TypeSortie.PerteOuVol] = "Perte ou vol" };
    static readonly Dictionary<StatutEquipement, string> StatutsEquipement = new()
    {
        [StatutEquipement.EnService] = "En service", [StatutEquipement.EnPanne] = "En panne", [StatutEquipement.EnMaintenance] = "En maintenance",
        [StatutEquipement.Arrete] = "À l'arrêt", [StatutEquipement.Reforme] = "Réformé",
    };
    static readonly Dictionary<CriticiteEquipement, string> Criticites = new() { [CriticiteEquipement.A] = "A", [CriticiteEquipement.B] = "B", [CriticiteEquipement.C] = "C" };
    static readonly Dictionary<CategorieVehicule, string> Categories = new()
    {
        [CategorieVehicule.Tourisme] = "Tourisme", [CategorieVehicule.Utilitaire] = "Utilitaire", [CategorieVehicule.Camion] = "Camion", [CategorieVehicule.Bus] = "Bus",
        [CategorieVehicule.Moto] = "Moto", [CategorieVehicule.Engin] = "Engin", [CategorieVehicule.Remorque] = "Remorque", [CategorieVehicule.Autre] = "Autre",
    };
    static readonly Dictionary<EnergieVehicule, string> Energies = new()
    {
        [EnergieVehicule.Essence] = "Essence", [EnergieVehicule.Diesel] = "Diesel", [EnergieVehicule.Hybride] = "Hybride",
        [EnergieVehicule.HybrideRechargeable] = "Hybride rechargeable", [EnergieVehicule.Electrique] = "Électrique", [EnergieVehicule.Gpl] = "GPL",
        [EnergieVehicule.Gnv] = "GNV", [EnergieVehicule.Autre] = "Autre",
    };
    static readonly Dictionary<ProprieteVehicule, string> Proprietes = new()
    {
        [ProprieteVehicule.Propriete] = "Propriété", [ProprieteVehicule.CreditBail] = "Crédit-bail", [ProprieteVehicule.LocationLongueDuree] = "Location longue durée",
        [ProprieteVehicule.LocationCourteDuree] = "Location courte durée", [ProprieteVehicule.MiseADisposition] = "Mise à disposition",
    };
    static readonly Dictionary<StatutVehicule, string> StatutsVehicule = new() { [StatutVehicule.EnService] = "En service", [StatutVehicule.Reforme] = "Réformé" };
    static readonly Dictionary<TypeAffectationVehicule, string> Affectations = new()
        { [TypeAffectationVehicule.Nominative] = "Nominative", [TypeAffectationVehicule.Service] = "Service", [TypeAffectationVehicule.Pool] = "Pool" };
    static readonly Dictionary<TypeMaintenance, string> TypesMaintenance = new()
    {
        [TypeMaintenance.PreventiveSystematique] = "Préventive systématique", [TypeMaintenance.PreventiveConditionnelle] = "Préventive conditionnelle",
        [TypeMaintenance.CorrectivePalliative] = "Corrective palliative", [TypeMaintenance.CorrectiveCurative] = "Corrective curative",
        [TypeMaintenance.Ameliorative] = "Améliorative", [TypeMaintenance.Reglementaire] = "Réglementaire",
    };
    static readonly Dictionary<PrioriteMaintenance, string> Priorites = new()
        { [PrioriteMaintenance.Urgente] = "Urgente", [PrioriteMaintenance.Haute] = "Haute", [PrioriteMaintenance.Normale] = "Normale", [PrioriteMaintenance.Basse] = "Basse" };
    static readonly Dictionary<StatutOrdreTravail, string> StatutsOrdre = new()
    {
        [StatutOrdreTravail.Brouillon] = "Brouillon", [StatutOrdreTravail.Planifie] = "Planifié", [StatutOrdreTravail.EnCours] = "En cours",
        [StatutOrdreTravail.AttentePieces] = "Attente de pièces", [StatutOrdreTravail.Termine] = "Terminé", [StatutOrdreTravail.Cloture] = "Clôturé", [StatutOrdreTravail.Annule] = "Annulé",
    };
    static readonly Dictionary<PeriodiciteMaintenance, string> Periodicites = new()
    {
        [PeriodiciteMaintenance.Jours] = "Jours", [PeriodiciteMaintenance.Semaines] = "Semaines", [PeriodiciteMaintenance.Mois] = "Mois",
        [PeriodiciteMaintenance.Annees] = "Années", [PeriodiciteMaintenance.Compteur] = "Compteur",
    };
    static readonly Dictionary<TypeEcheanceVehicule, string> TypesEcheance = new()
    {
        [TypeEcheanceVehicule.Vignette] = "Vignette", [TypeEcheanceVehicule.VisiteTechnique] = "Visite technique", [TypeEcheanceVehicule.CarteGrise] = "Carte grise",
        [TypeEcheanceVehicule.AutorisationTransport] = "Autorisation de transport", [TypeEcheanceVehicule.Tachygraphe] = "Tachygraphe",
        [TypeEcheanceVehicule.Extincteur] = "Extincteur", [TypeEcheanceVehicule.ControlePollution] = "Contrôle de pollution", [TypeEcheanceVehicule.Autre] = "Autre",
    };
    static readonly Dictionary<FormuleAssurance, string> Formules = new()
    {
        [FormuleAssurance.ResponsabiliteCivile] = "Responsabilité civile", [FormuleAssurance.TiersEtendu] = "Tiers étendu",
        [FormuleAssurance.TousRisques] = "Tous risques", [FormuleAssurance.Flotte] = "Flotte", [FormuleAssurance.Autre] = "Autre",
    };
    static readonly Dictionary<TypeDepenseVehicule, string> TypesDepense = new()
    {
        [TypeDepenseVehicule.Entretien] = "Entretien", [TypeDepenseVehicule.Reparation] = "Réparation", [TypeDepenseVehicule.Pneumatiques] = "Pneumatiques",
        [TypeDepenseVehicule.Lavage] = "Lavage", [TypeDepenseVehicule.Peage] = "Péage", [TypeDepenseVehicule.Parking] = "Parking", [TypeDepenseVehicule.Amende] = "Amende",
        [TypeDepenseVehicule.Taxe] = "Taxe", [TypeDepenseVehicule.Location] = "Location", [TypeDepenseVehicule.Accessoire] = "Accessoire", [TypeDepenseVehicule.Autre] = "Autre",
    };
    static readonly Dictionary<TypeSinistre, string> TypesSinistre = new()
    {
        [TypeSinistre.Accident] = "Accident", [TypeSinistre.BrisDeGlace] = "Bris de glace", [TypeSinistre.Vol] = "Vol", [TypeSinistre.TentativeVol] = "Tentative de vol",
        [TypeSinistre.Incendie] = "Incendie", [TypeSinistre.Vandalisme] = "Vandalisme", [TypeSinistre.EvenementNaturel] = "Événement naturel", [TypeSinistre.Autre] = "Autre",
    };
    static readonly Dictionary<ResponsabiliteSinistre, string> Responsabilites = new()
    {
        [ResponsabiliteSinistre.Indeterminee] = "Indéterminée", [ResponsabiliteSinistre.NonResponsable] = "Non responsable",
        [ResponsabiliteSinistre.Partagee] = "Partagée", [ResponsabiliteSinistre.Responsable] = "Responsable",
    };
    static readonly Dictionary<StatutSinistre, string> StatutsSinistre = new()
    {
        [StatutSinistre.Declare] = "Déclaré", [StatutSinistre.EnExpertise] = "En expertise", [StatutSinistre.EnReparation] = "En réparation",
        [StatutSinistre.Indemnise] = "Indemnisé", [StatutSinistre.Clos] = "Clos", [StatutSinistre.SansSuite] = "Sans suite",
    };

    static readonly Dictionary<ModePaiementCarburant, string> ModesPaiement = new()
        { [ModePaiementCarburant.Carte] = "Carte", [ModePaiementCarburant.Bon] = "Bon", [ModePaiementCarburant.Especes] = "Espèces", [ModePaiementCarburant.Autre] = "Autre" };

    static string Lib<T>(Dictionary<T, string> d, T v) where T : struct, Enum => d.TryGetValue(v, out var l) ? l : v.ToString();
    static string Liste<T>(Dictionary<T, string> d) where T : notnull => string.Join(", ", d.Values);

    /// <summary>Valeur d'une liste : libellé, nom technique ou synonyme, sans tenir compte des accents ni de la casse ; null si la cellule est vide.</summary>
    static T? Valeur<T>(string? s, Dictionary<T, string> d, string colonne, int ligne, List<string> anomalies, Dictionary<string, T>? synonymes = null) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var n = Xlsx.Normaliser(s);
        foreach (var (k, l) in d)
            if (Xlsx.Normaliser(l) == n || Xlsx.Normaliser(k.ToString()) == n) return k;
        if (synonymes != null && synonymes.TryGetValue(n, out var syn)) return syn;
        throw new ErreurMetier($"Ligne {ligne} : « {s} » n'est pas une valeur reconnue pour « {colonne} » ({Liste(d)}).");
    }

    // ───────────── Lecture du classeur ─────────────

    static List<LigneExcel> Lire(Stream flux, string nom, ColonneModele[] colonnes)
    {
        List<FeuilleLue> feuilles;
        try { feuilles = Xlsx.Lire(flux); }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or KeyNotFoundException)
        { throw new ErreurMetier(ex.Message.StartsWith("Ce fichier") ? ex.Message : "Fichier Excel illisible : enregistrez-le au format .xlsx."); }
        var obligatoires = colonnes.Where(c => c.Obligatoire).ToList();
        bool Convient(FeuilleLue f)
        {
            var (entetes, _) = f.Tableau();
            return obligatoires.All(c => c.Cles.Any(k => entetes.Contains(k) || entetes.Contains(k + "*")));
        }
        var feuille = feuilles.FirstOrDefault(f => Xlsx.Normaliser(f.Nom) == Xlsx.Normaliser(nom))
                      ?? feuilles.FirstOrDefault(f => !Xlsx.Normaliser(f.Nom).StartsWith("notice") && Convient(f))
                      ?? throw new ErreurMetier($"Le classeur ne contient pas de feuille « {nom} » (téléchargez le modèle pour voir les colonnes attendues).");
        var (ent, lignes) = feuille.Tableau();
        var manquantes = obligatoires.Where(c => !c.Cles.Any(k => ent.Contains(k) || ent.Contains(k + "*"))).Select(c => c.Entete).ToList();
        if (manquantes.Count > 0) throw new ErreurMetier($"Colonnes obligatoires absentes de la feuille « {feuille.Nom} » : {string.Join(", ", manquantes)}.");
        if (lignes.Count == 0) throw new ErreurMetier($"La feuille « {feuille.Nom} » ne contient aucune ligne à importer.");
        if (lignes.Count > 5000) throw new ErreurMetier("5 000 lignes au plus par import : découpez le fichier.");
        return lignes.Select((l, i) => new LigneExcel(l, i + 2)).ToList();
    }

    static FeuilleXlsx Notice(string titre, params (string Feuille, string Description, ColonneModele[] Colonnes)[] feuilles) =>
        new("Notice", [new("Feuille", 20), new("Colonne", 30), new("Obligatoire", 11), new("Explication", 100)],
            new object?[][] { [titre, "", "", "Une cellule vide garde la valeur existante lors d'une mise à jour. Les colonnes grisées de l'export (état, cumuls…) sont ignorées à l'import."] }
                .Concat(feuilles.SelectMany(f => new object?[][] { [f.Feuille, "", "", f.Description] }
                    .Concat(f.Colonnes.Select(c => new object?[] { "", c.Entete, c.Obligatoire ? "Oui" : "", c.Aide })))));

    static List<ColonneXlsx> Entetes(ColonneModele[] colonnes, params ColonneXlsx[] infos) =>
        colonnes.Select(c => new ColonneXlsx(c.Entete + (c.Obligatoire ? " *" : ""), c.Largeur, c.Format)).Concat(infos).ToList();

    /// <summary>Exécute les opérations préparées (ou les compte seulement en vérification) ; chaque ligne est indépendante.</summary>
    async Task<ResultatImportExcel> Executer(string feuille, int lignes, List<(int Ligne, bool Creation, Func<Task> Action)> ops, int ignores, List<string> anomalies, bool simulation)
    {
        int crees = 0, maj = 0;
        if (simulation)
            return new(true, feuille, lignes, ops.Count(o => o.Creation), ops.Count(o => !o.Creation), ignores, anomalies);
        foreach (var (ligne, creation, action) in ops)
        {
            try
            {
                await action();
                if (creation) crees++; else maj++;
            }
            catch (Exception ex) when (ex is ErreurMetier or ErreurDroit or ConflitGmao or InvalidOperationException or DbUpdateException)
            {
                ignores++;
                var msg = ex is DbUpdateException ? "enregistrement refusé par la base de données" : ex.Message;
                anomalies.Add(msg.StartsWith("Ligne ") ? msg : $"Ligne {ligne} : {msg}");
            }
            finally { db.ChangeTracker.Clear(); }
        }
        return new(false, feuille, lignes, crees, maj, ignores, anomalies);
    }

    // ───────────── Référentiels (code ou libellé) ─────────────

    sealed class Refs
    {
        public required List<Depot> Depots { get; init; }
        public required List<ServiceRh> Services { get; init; }
        public required List<Employe> Employes { get; init; }
        public required List<Tier> Tiers { get; init; }

        static bool Egal(string? a, string? b) => a != null && b != null && Xlsx.Normaliser(a) == Xlsx.Normaliser(b);

        public int? Depot(string? s, int ligne, string colonne = "Site")
        {
            if (s == null) return null;
            return (Depots.FirstOrDefault(d => Egal(d.Code, s)) ?? Depots.FirstOrDefault(d => Egal(d.Libelle, s)))?.Id
                   ?? throw new ErreurMetier($"Ligne {ligne} : {colonne.ToLowerInvariant()} « {s} » introuvable ou non autorisé (code ou libellé du dépôt).");
        }
        public int? Service(string? s, int ligne)
        {
            if (s == null) return null;
            return (Services.FirstOrDefault(d => Egal(d.Code, s)) ?? Services.FirstOrDefault(d => Egal(d.Libelle, s)))?.Id
                   ?? throw new ErreurMetier($"Ligne {ligne} : service « {s} » introuvable.");
        }
        public int? Employe(string? s, int ligne, string colonne)
        {
            if (s == null) return null;
            return (Employes.FirstOrDefault(e => Egal(e.Matricule, s)) ?? Employes.FirstOrDefault(e => Egal(e.Prenom + " " + e.Nom, s) || Egal(e.Nom + " " + e.Prenom, s)))?.Id
                   ?? throw new ErreurMetier($"Ligne {ligne} : {colonne.ToLowerInvariant()} « {s} » introuvable (matricule ou nom de l'employé).");
        }
        public int? Tiers_(string? s, int ligne, string colonne)
        {
            if (s == null) return null;
            return (Tiers.FirstOrDefault(t => Egal(t.Code, s)) ?? Tiers.FirstOrDefault(t => Egal(t.RaisonSociale, s)))?.Id
                   ?? throw new ErreurMetier($"Ligne {ligne} : {colonne.ToLowerInvariant()} « {s} » introuvable (code ou raison sociale du tiers).");
        }
    }

    async Task<Refs> Referentiels()
    {
        var ids = await acces.Depots();
        return new Refs
        {
            Depots = await db.Depots.AsNoTracking().Where(d => !d.Virtuel && (ids == null || ids.Contains(d.Id))).ToListAsync(),
            Services = await db.ServicesRh.AsNoTracking().ToListAsync(),
            Employes = await db.Employes.AsNoTracking().ToListAsync(),
            Tiers = await db.Tiers.AsNoTracking().ToListAsync(),
        };
    }

    async Task<Dictionary<int, string>> NomsDepots() => await db.Depots.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Libelle);
    async Task<Dictionary<int, string>> Matricules() => await db.Employes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Matricule);
    async Task<Dictionary<int, string>> CodesTiers() => await db.Tiers.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code);
    static string? N(Dictionary<int, string> d, int? id) => id != null && d.TryGetValue(id.Value, out var v) ? v : null;

    async Task Exiger(string module, ActionDroit action, Func<Parametres, bool> actif, string nom)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!actif(p)) throw new ErreurMetier($"Le module {nom} est désactivé (Administration › Modules).");
        await droits.Exiger(module, action);
    }

    // ═════════════ Immobilisations ═════════════

    public static readonly ColonneModele[] ColonnesImmo =
    [
        C("Code", l: 12, a: "Vide : attribué automatiquement. Un code existant met la fiche à jour.", al: ["Code immobilisation", "N° immobilisation"]),
        C("Désignation", l: 32, o: true, al: ["Libellé", "Bien", "Nom"]),
        C("Catégorie", l: 18, o: true, a: "Code ou libellé de la catégorie d'immobilisation", al: ["Famille", "Classe"]),
        C("Immobilisation principale", l: 14, a: "Code de l'immobilisation dont ce bien est un composant", al: ["Parent", "Composant de"]),
        C("Mode d'acquisition", l: 18, a: "Achat, Production immobilisée, Apport, Don, Reprise ou Location-financement (défaut : Achat, ou Reprise s'il y a des amortissements antérieurs)", al: ["Mode", "Acquisition"]),
        C("Date d'acquisition", "date", 14, o: true, al: ["Acquis le", "Date achat"]),
        C("Valeur brute", "montant", 14, o: true, a: "Coût d'entrée (prix d'achat et frais directement attribuables)", al: ["Valeur d'origine", "Coût d'acquisition", "Montant"]),
        C("Valeur résiduelle", "montant", 12),
        C("Méthode", l: 16, a: "Linéaire, Dégressif, Unités d'œuvre ou Non amortissable (vide : celle de la catégorie)", al: ["Mode d'amortissement", "Méthode d'amortissement"]),
        C("Durée (mois)", "nombre", 10, a: "Vide : durée de la catégorie", al: ["Durée", "Durée d'utilité"]),
        C("Coefficient", "nombre", 10, a: "Dégressif seulement (vide : selon la durée)"),
        C("Unités totales", "nombre", 12, a: "Unités d'œuvre seulement (heures, km, cycles attendus)"),
        C("Fournisseur", l: 16, a: "Code ou raison sociale du fournisseur"),
        C("Référence pièce", l: 16, al: ["Facture", "N° facture", "Référence"]),
        C("Site", l: 16, o: true, a: "Code ou libellé du dépôt où se trouve le bien", al: ["Dépôt", "Site d'affectation"]),
        C("Service", l: 16, a: "Code ou libellé du service"),
        C("Responsable", l: 12, a: "Matricule ou nom de l'employé"),
        C("Localisation", l: 18, al: ["Emplacement"]),
        C("N° de série", l: 16, al: ["Numéro de série", "Série"]),
        C("Marque", l: 14), C("Modèle", l: 14),
        C("Fin de garantie", "date", 14, al: ["Garantie"]),
        C("Équipement GMAO", l: 14, a: "Code de l'équipement de maintenance rattaché", al: ["Équipement"]),
        C("Date de reprise", "date", 14, a: "Reprise d'un bien déjà amorti : date du cumul ci-après"),
        C("Amortissements antérieurs", "montant", 14, a: "Cumul des amortissements avant l'ERP", al: ["Cumul antérieur"]),
        C("Date de mise en service", "date", 14, a: "Renseignée : le bien est mis en service (début de l'amortissement)", al: ["Mise en service"]),
        C("Notes", l: 30),
    ];

    static readonly ColonneXlsx[] InfosImmo =
    [
        new("État", 11), new("Cumul des amortissements", 14, "montant"), new("Dépréciations", 12, "montant"), new("Valeur nette comptable", 14, "montant"),
        new("Date de sortie", 12, "date"), new("Type de sortie", 14), new("Prix de cession", 12, "montant"),
    ];

    public FeuilleXlsx[] ModeleImmo() =>
        [new("Immobilisations", Entetes(ColonnesImmo), []), Notice("Immobilisations", ("Immobilisations", "Registre des immobilisations : une ligne par bien.", ColonnesImmo))];

    public async Task<byte[]> ExporterImmo(bool sorties)
    {
        await Exiger(Modules.Immobilisations, ActionDroit.Lire, p => p.ImmoActive, "Immobilisations");
        var ids = await acces.Depots();
        var l = await db.Immobilisations.AsNoTracking().Where(i => (ids == null || ids.Contains(i.DepotId)) && (sorties || i.Statut != StatutImmobilisation.Sortie))
            .OrderBy(i => i.Code).ToListAsync();
        var cats = await db.CategoriesImmobilisation.AsNoTracking().ToListAsync();
        var codes = l.ToDictionary(i => i.Id, i => i.Code);
        var depots = await NomsDepots(); var mats = await Matricules(); var tiers = await CodesTiers();
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var eqs = await db.Equipements.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Code);
        var lignes = l.Select(i => new object?[]
        {
            i.Code, i.Designation, cats.FirstOrDefault(c => c.Id == i.CategorieId)?.Code, N(codes, i.ParentId), Lib(Modes, i.ModeAcquisition), i.DateAcquisition,
            i.ValeurBrute, i.ValeurResiduelle, Lib(Methodes, i.Methode), i.DureeMois, i.Coefficient, i.UnitesTotales, N(tiers, i.FournisseurId), i.ReferencePiece,
            N(depots, i.DepotId), N(services, i.ServiceId), N(mats, i.ResponsableId), i.Localisation, i.NumeroSerie, i.Marque, i.Modele, i.FinGarantie,
            N(eqs, i.EquipementId), i.DateReprise, i.AmortissementsAnterieurs == 0 ? null : i.AmortissementsAnterieurs, i.DateMiseEnService, i.Notes,
            Lib(StatutsImmo, i.Statut), i.CumulAmortissements, i.CumulDepreciations, i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations,
            i.DateSortie, i.TypeSortie == null ? null : Lib(Sorties, i.TypeSortie.Value), i.PrixCession,
        });
        var colsCat = new ColonneModele[] { C("Code", l: 10), C("Libellé", l: 30), C("Nature", l: 14), C("Méthode", l: 16), C("Durée (mois)", "nombre", 10) };
        var categories = new FeuilleXlsx("Catégories", colsCat.Select(c => new ColonneXlsx(c.Entete, c.Largeur, c.Format)).ToList(),
            cats.OrderBy(c => c.Code).Select(c => new object?[] { c.Code, c.Libelle, c.Nature.ToString(), Lib(Methodes, c.Methode), c.DureeMois }));
        return Xlsx.Ecrire([new("Immobilisations", Entetes(ColonnesImmo, InfosImmo), lignes), categories,
            Notice("Immobilisations", ("Immobilisations", "Registre des immobilisations : une ligne par bien.", ColonnesImmo), ("Catégories", "Catégories existantes (référence, non importée).", colsCat))]);
    }

    public async Task<ResultatImportExcel> ImporterImmo(Stream flux, bool mettreAJour, bool simulation)
    {
        await Exiger(Modules.Immobilisations, ActionDroit.Creer, p => p.ImmoActive, "Immobilisations");
        var c = ColonnesImmo;
        var lignes = Lire(flux, "Immobilisations", c);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var refs = await Referentiels();
        var cats = await db.CategoriesImmobilisation.AsNoTracking().ToListAsync();
        var existants = await db.Immobilisations.AsNoTracking().Include(i => i.Couts).ToListAsync();
        var codesFichier = lignes.Select(l => l.S(c[0])).Where(x => x != null).Select(x => x!.ToUpperInvariant()).ToHashSet();
        var codesEq = await db.Equipements.AsNoTracking().Select(e => new { e.Id, e.Code }).ToListAsync();
        var anomalies = new List<string>(); var ops = new List<(int, bool, Func<Task>)>(); var ignores = 0; var vus = new HashSet<string>();
        // Les biens principaux avant leurs composants
        foreach (var l in lignes.OrderBy(x => x.S(c[3]) == null ? 0 : 1).ThenBy(x => x.Numero))
        {
            try
            {
                var code = l.S(c[0]);
                if (code != null && !vus.Add(code.ToUpperInvariant())) throw new ErreurMetier($"Ligne {l.Numero} : le code {code} figure deux fois dans le fichier.");
                var x = code == null ? null : existants.FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
                if (x != null && !mettreAJour) { ignores++; continue; }
                if (x?.Statut == StatutImmobilisation.Sortie) throw new ErreurMetier($"Ligne {l.Numero} : l'immobilisation {x.Code} est sortie, elle ne se modifie plus.");
                var designation = l.S(c[1]) ?? x?.Designation ?? throw new ErreurMetier($"Ligne {l.Numero} : désignation manquante.");
                var catTexte = l.S(c[2]);
                var cat = catTexte == null ? cats.FirstOrDefault(k => k.Id == x?.CategorieId)
                    : cats.FirstOrDefault(k => Xlsx.Normaliser(k.Code) == Xlsx.Normaliser(catTexte)) ?? cats.FirstOrDefault(k => Xlsx.Normaliser(k.Libelle) == Xlsx.Normaliser(catTexte));
                if (cat == null) throw new ErreurMetier(catTexte == null ? $"Ligne {l.Numero} : catégorie manquante." : $"Ligne {l.Numero} : catégorie « {catTexte} » introuvable (code ou libellé).");
                var dateAcq = l.Date(c[5]) ?? x?.DateAcquisition ?? throw new ErreurMetier(l.S(c[5]) == null ? $"Ligne {l.Numero} : date d'acquisition manquante." : $"Ligne {l.Numero} : date d'acquisition « {l.S(c[5])} » non reconnue.");
                var brut = LigneExcel.Nombre(l.S(c[6]));
                if (l.S(c[6]) != null && brut == null) throw new ErreurMetier($"Ligne {l.Numero} : valeur brute « {l.S(c[6])} » non reconnue.");
                if (x == null && brut == null) throw new ErreurMetier($"Ligne {l.Numero} : valeur brute manquante.");
                var depot = refs.Depot(l.S(c[14]), l.Numero) ?? x?.DepotId ?? throw new ErreurMetier($"Ligne {l.Numero} : site manquant.");
                var anterieurs = LigneExcel.Nombre(l.S(c[24])) ?? x?.AmortissementsAnterieurs ?? 0;
                var mode = Valeur(l.S(c[4]), Modes, c[4].Entete, l.Numero, anomalies,
                    new() { ["production"] = ModeAcquisition.ProductionPropre, ["creditbail"] = ModeAcquisition.LocationFinancement, ["leasing"] = ModeAcquisition.LocationFinancement })
                    ?? x?.ModeAcquisition ?? (anterieurs > 0 ? ModeAcquisition.Reprise : ModeAcquisition.Achat);
                var methode = Valeur(l.S(c[8]), Methodes, c[8].Entete, l.Numero, anomalies,
                    new() { ["lineaire"] = MethodeAmortissement.Lineaire, ["degressif"] = MethodeAmortissement.Degressif, ["usage"] = MethodeAmortissement.UnitesOeuvre })
                    ?? (catTexte == null ? x?.Methode : null);
                var parentCode = l.S(c[3]);
                if (parentCode != null && !existants.Any(i => string.Equals(i.Code, parentCode, StringComparison.OrdinalIgnoreCase)) && !codesFichier.Contains(parentCode.ToUpperInvariant()))
                    throw new ErreurMetier($"Ligne {l.Numero} : immobilisation principale {parentCode} introuvable.");
                var eqCode = l.S(c[22]);
                int? equipement = eqCode == null ? x?.EquipementId
                    : codesEq.FirstOrDefault(e => string.Equals(e.Code, eqCode, StringComparison.OrdinalIgnoreCase))?.Id ?? throw new ErreurMetier($"Ligne {l.Numero} : équipement GMAO {eqCode} introuvable.");
                var miseEnService = l.Date(c[25]);
                if (l.S(c[25]) != null && miseEnService == null) throw new ErreurMetier($"Ligne {l.Numero} : date de mise en service « {l.S(c[25])} » non reconnue.");
                var fournisseur = refs.Tiers_(l.S(c[12]), l.Numero, "Fournisseur") ?? x?.FournisseurId;
                var service = refs.Service(l.S(c[15]), l.Numero) ?? x?.ServiceId;
                var responsable = refs.Employe(l.S(c[16]), l.Numero, "Responsable") ?? x?.ResponsableId;
                // Éléments de coût : la valeur brute devient l'élément saisi (les lignes de facture et ordres de travail restent)
                List<CoutSaisie>? couts = null;
                if (x == null) couts = brut > 0 ? [new CoutSaisie(null, dateAcq, mode == ModeAcquisition.Reprise ? "Valeur d'origine (reprise)" : "Coût d'acquisition", brut.Value)] : [];
                else if (x.Statut == StatutImmobilisation.EnCours)
                {
                    var manuels = x.Couts.Where(k => k.Origine is OrigineCout.Saisie or OrigineCout.Reprise).ToList();
                    var autres = x.Couts.Sum(k => k.Montant) - manuels.Sum(k => k.Montant);
                    couts = manuels.Select(k => new CoutSaisie(k.Id, k.Date, k.Libelle, k.Montant)).ToList();
                    if (brut != null && brut != x.ValeurBrute)
                    {
                        if (manuels.Count > 1 || brut < autres)
                            anomalies.Add($"Ligne {l.Numero} ({x.Code}) : valeur brute non modifiée (plusieurs éléments de coût) : corrigez-les dans la fiche.");
                        else couts = [new CoutSaisie(manuels.FirstOrDefault()?.Id, manuels.FirstOrDefault()?.Date ?? dateAcq, manuels.FirstOrDefault()?.Libelle ?? "Coût d'acquisition", brut.Value - autres)];
                    }
                }
                else if (brut != null && brut != x.ValeurBrute)
                    anomalies.Add($"Ligne {l.Numero} ({x.Code}) : en service, la valeur brute ne se modifie que par un ajout de coût dans la fiche.");
                var s = new ImmobilisationSaisie(code, designation, cat.Id, null, mode, dateAcq, fournisseur, x?.FactureAchatId, l.S(c[13]) ?? x?.ReferencePiece,
                    LigneExcel.Nombre(l.S(c[7])) ?? x?.ValeurResiduelle ?? 0, methode, LigneExcel.Nombre(l.S(c[9])) is { } du ? (int)du : catTexte == null ? x?.DureeMois : null,
                    LigneExcel.Nombre(l.S(c[10])) ?? (catTexte == null ? x?.Coefficient : null), LigneExcel.Nombre(l.S(c[11])) ?? x?.UnitesTotales, depot, service, responsable,
                    l.S(c[17]) ?? x?.Localisation, l.S(c[18]) ?? x?.NumeroSerie, l.S(c[19]) ?? x?.Marque, l.S(c[20]) ?? x?.Modele, l.Date(c[21]) ?? x?.FinGarantie, equipement,
                    l.S(c[26]) ?? x?.Notes, l.Date(c[23]) ?? x?.DateReprise, anterieurs, couts);
                var id = x?.Id; var ligne = l.Numero; var enCours = x == null || x.Statut == StatutImmobilisation.EnCours;
                ops.Add((ligne, x == null, async () =>
                {
                    int? parentId = parentCode == null ? id == null ? null : existants.First(i => i.Id == id).ParentId
                        : await db.Immobilisations.Where(i => i.Code == parentCode.ToUpper() || i.Code == parentCode).Select(i => (int?)i.Id).FirstOrDefaultAsync()
                          ?? throw new ErreurMetier($"immobilisation principale {parentCode} introuvable.");
                    dynamic r = await immo.Enregistrer(id, s with { ParentId = parentId });
                    int nouvelId = r.Id;
                    if (miseEnService != null && enCours)
                    {
                        db.ChangeTracker.Clear();
                        var version = await db.Immobilisations.AsNoTracking().Where(i => i.Id == nouvelId).Select(i => i.Version).FirstAsync();
                        await immo.MettreEnService(nouvelId, new MiseEnServiceSaisie(miseEnService.Value, null, p.ImmoCreerEquipement && equipement == null, version));
                    }
                }));
            }
            catch (ErreurMetier ex) { ignores++; anomalies.Add(ex.Message); }
        }
        return await Executer("Immobilisations", lignes.Count, ops, ignores, anomalies, simulation);
    }

    // ═════════════ Équipements GMAO ═════════════

    public static readonly ColonneModele[] ColonnesEquipement =
    [
        C("Code", l: 12, a: "Vide : attribué automatiquement. Un code existant met la fiche à jour.", al: ["Code équipement", "Référence"]),
        C("Désignation", l: 30, o: true, al: ["Libellé", "Nom", "Équipement"]),
        C("Famille", l: 16, a: "Code ou libellé de la famille (créée si elle n'existe pas)"),
        C("Équipement parent", l: 14, a: "Code de l'installation ou de la ligne dont il fait partie", al: ["Parent"]),
        C("Site", l: 16, o: true, a: "Code ou libellé du dépôt", al: ["Dépôt"]),
        C("Localisation", l: 18, al: ["Emplacement"]),
        C("Criticité", l: 9, a: "A (arrêt de production ou sécurité), B ou C (défaut : B)"),
        C("Fabricant", l: 14, al: ["Marque"]), C("Modèle", l: 14), C("N° de série", l: 16, al: ["Numéro de série", "Série"]),
        C("Année de fabrication", "nombre", 10, al: ["Année"]),
        C("Caractéristiques techniques", l: 30, al: ["Caractéristiques"]),
        C("Date d'acquisition", "date", 14),
        C("Fournisseur", l: 16, a: "Code ou raison sociale du fournisseur"),
        C("Référence d'acquisition", l: 16, al: ["Facture", "Référence pièce"]),
        C("Coût d'acquisition", "montant", 14, al: ["Valeur d'achat"]),
        C("Mise en service", "date", 14, al: ["Date de mise en service"]),
        C("Fin de garantie", "date", 14, al: ["Garantie"]),
        C("Durée de vie (années)", "nombre", 10, al: ["Durée de vie"]),
        C("Valeur de remplacement", "montant", 14),
        C("Unité du compteur", l: 10, a: "heures, km, cycles… (vide : pas de compteur)", al: ["Unité"]),
        C("Compteur", "nombre", 12, a: "Création : compteur initial. Mise à jour : relevé enregistré s'il est supérieur au compteur actuel."),
        C("Responsable", l: 12, a: "Matricule ou nom de l'employé (technicien responsable)"),
        C("Notes", l: 30),
    ];

    static readonly ColonneXlsx[] InfosEquipement = [new("État", 12), new("Véhicule", 14), new("Immobilisation", 12)];

    public FeuilleXlsx[] ModeleEquipements() =>
        [new("Équipements", Entetes(ColonnesEquipement), []), Notice("GMAO", ("Équipements", "Équipements de maintenance : une ligne par équipement. Les véhicules se gèrent dans le parc automobile.", ColonnesEquipement))];

    public async Task<byte[]> ExporterGmao(bool reformes, DateOnly? du, DateOnly? au)
    {
        await Exiger(Modules.Gmao, ActionDroit.Lire, p => p.GmaoActive, "GMAO");
        var ids = await acces.Depots();
        var l = await db.Equipements.AsNoTracking().Where(e => (ids == null || ids.Contains(e.DepotId)) && (reformes || e.Statut != StatutEquipement.Reforme))
            .OrderBy(e => e.Code).ToListAsync();
        var codes = await db.Equipements.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Code);
        var familles = await db.FamillesEquipement.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code);
        var depots = await NomsDepots(); var mats = await Matricules(); var tiers = await CodesTiers();
        var vehicules = await db.Vehicules.AsNoTracking().ToDictionaryAsync(v => v.EquipementId, v => v.Immatriculation);
        var immos = await db.Immobilisations.AsNoTracking().Where(i => i.EquipementId != null).Select(i => new { i.EquipementId, i.Code }).ToListAsync();
        var lignes = l.Select(e => new object?[]
        {
            e.Code, e.Designation, N(familles, e.FamilleId), N(codes, e.ParentId), N(depots, e.DepotId), e.Localisation, Lib(Criticites, e.Criticite), e.Fabricant, e.Modele,
            e.NumeroSerie, e.AnneeFabrication, e.CaracteristiquesTechniques, e.DateAcquisition, N(tiers, e.FournisseurId), e.ReferenceAcquisition, e.CoutAcquisition,
            e.DateMiseEnService, e.FinGarantie, e.DureeVieAnnees, e.ValeurRemplacement, e.UniteCompteur, e.UniteCompteur == null ? null : e.Compteur, N(mats, e.ResponsableId), e.Notes,
            Lib(StatutsEquipement, e.Statut), vehicules.GetValueOrDefault(e.Id), immos.FirstOrDefault(i => i.EquipementId == e.Id)?.Code,
        });
        var visibles = (await db.Equipements.AsNoTracking().Where(e => ids == null || ids.Contains(e.DepotId)).Select(e => e.Id).ToListAsync()).ToHashSet();
        var d1 = du ?? DateOnly.MinValue; var d2 = au ?? DateOnly.MaxValue;
        var ordres = (await db.OrdresTravail.AsNoTracking().Where(o => o.DatePrevue >= d1 && o.DatePrevue <= d2).OrderByDescending(o => o.DatePrevue).ThenByDescending(o => o.Id).ToListAsync())
            .Where(o => visibles.Contains(o.EquipementId)).ToList();
        var colsOt = new ColonneXlsx[]
        {
            new("Numéro", 14), new("Titre", 30), new("Type", 20), new("Priorité", 10), new("Équipement", 12), new("État", 14), new("Date prévue", 12, "date"),
            new("Technicien", 12), new("Début", 14, "date"), new("Fin", 14, "date"), new("Défaillance", 10), new("Main-d'œuvre", 12, "montant"),
            new("Pièces", 12, "montant"), new("Externe", 12, "montant"), new("Coût total", 12, "montant"),
        };
        var lOt = ordres.Select(o => new object?[]
        {
            o.Numero, o.Titre, Lib(TypesMaintenance, o.Type), Lib(Priorites, o.Priorite), N(codes, o.EquipementId), Lib(StatutsOrdre, o.Statut), o.DatePrevue,
            N(mats, o.TechnicienId), o.Debut?.ToLocalTime(), o.Fin?.ToLocalTime(), o.Defaillance, o.CoutMainOeuvre, o.CoutPieces, o.CoutExterne, o.CoutTotal,
        });
        var plans = (await db.PlansMaintenance.AsNoTracking().OrderBy(x => x.Code).ToListAsync()).Where(x => visibles.Contains(x.EquipementId)).ToList();
        var colsPlan = new ColonneXlsx[]
        {
            new("Code", 12), new("Libellé", 30), new("Équipement", 12), new("Type", 20), new("Périodicité", 12), new("Intervalle", 10, "nombre"),
            new("Dernière date", 12, "date"), new("Prochaine date", 12, "date"), new("Prochain compteur", 12, "nombre"), new("Actif", 8),
        };
        var lPlan = plans.Select(x => new object?[]
        {
            x.Code, x.Libelle, N(codes, x.EquipementId), Lib(TypesMaintenance, x.Type), Lib(Periodicites, x.Periodicite), x.Intervalle, x.DerniereDate, x.ProchaineDate, x.ProchainCompteur, x.Actif,
        });
        return Xlsx.Ecrire([new("Équipements", Entetes(ColonnesEquipement, InfosEquipement), lignes), new("Ordres de travail", colsOt, lOt), new("Plans préventifs", colsPlan, lPlan),
            Notice("GMAO", ("Équipements", "Équipements de maintenance : une ligne par équipement. Seule cette feuille est importée.", ColonnesEquipement))]);
    }

    public async Task<ResultatImportExcel> ImporterEquipements(Stream flux, bool mettreAJour, bool simulation)
    {
        await Exiger(Modules.Gmao, ActionDroit.Creer, p => p.GmaoActive, "GMAO");
        var c = ColonnesEquipement;
        var lignes = Lire(flux, "Équipements", c);
        var refs = await Referentiels();
        var existants = await db.Equipements.AsNoTracking().ToListAsync();
        var vehicules = await db.Vehicules.AsNoTracking().Select(v => new { v.EquipementId, v.Immatriculation }).ToListAsync();
        var familles = await db.FamillesEquipement.AsNoTracking().ToListAsync();
        var codesFichier = lignes.Select(l => l.S(c[0])).Where(x => x != null).Select(x => x!.ToUpperInvariant()).ToHashSet();
        var anomalies = new List<string>(); var ops = new List<(int, bool, Func<Task>)>(); var ignores = 0; var vus = new HashSet<string>();
        var nouvellesFamilles = new Dictionary<string, string>();
        foreach (var l in lignes.OrderBy(x => x.S(c[3]) == null ? 0 : 1).ThenBy(x => x.Numero))
        {
            try
            {
                var code = l.S(c[0]);
                if (code != null && !vus.Add(code.ToUpperInvariant())) throw new ErreurMetier($"Ligne {l.Numero} : le code {code} figure deux fois dans le fichier.");
                var x = code == null ? null : existants.FirstOrDefault(e => string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase));
                if (x != null && !mettreAJour) { ignores++; continue; }
                if (x != null && vehicules.FirstOrDefault(v => v.EquipementId == x.Id) is { } veh)
                    throw new ErreurMetier($"Ligne {l.Numero} : {x.Code} est le véhicule {veh.Immatriculation} : modifiez-le dans le parc automobile.");
                if (x?.Statut == StatutEquipement.Reforme) throw new ErreurMetier($"Ligne {l.Numero} : l'équipement {x.Code} est réformé.");
                var designation = l.S(c[1]) ?? x?.Designation ?? throw new ErreurMetier($"Ligne {l.Numero} : désignation manquante.");
                var depot = refs.Depot(l.S(c[4]), l.Numero) ?? x?.DepotId ?? throw new ErreurMetier($"Ligne {l.Numero} : site manquant.");
                var famTexte = l.S(c[2]);
                int? familleId = x?.FamilleId; string? familleACreer = null;
                if (famTexte != null)
                {
                    var f = familles.FirstOrDefault(k => Xlsx.Normaliser(k.Code) == Xlsx.Normaliser(famTexte)) ?? familles.FirstOrDefault(k => Xlsx.Normaliser(k.Libelle) == Xlsx.Normaliser(famTexte));
                    if (f != null) familleId = f.Id;
                    else
                    {
                        familleACreer = famTexte;
                        if (nouvellesFamilles.TryAdd(Xlsx.Normaliser(famTexte), famTexte)) anomalies.Add($"Famille « {famTexte} » créée à l'import.");
                    }
                }
                var parentCode = l.S(c[3]);
                if (parentCode != null && !existants.Any(e => string.Equals(e.Code, parentCode, StringComparison.OrdinalIgnoreCase)) && !codesFichier.Contains(parentCode.ToUpperInvariant()))
                    throw new ErreurMetier($"Ligne {l.Numero} : équipement parent {parentCode} introuvable.");
                var crit = Valeur(l.S(c[6]), Criticites, c[6].Entete, l.Numero, anomalies) ?? x?.Criticite ?? CriticiteEquipement.B;
                foreach (var k in new[] { 12, 16, 17 })
                    if (l.S(c[k]) != null && l.Date(c[k]) == null) throw new ErreurMetier($"Ligne {l.Numero} : date « {l.S(c[k])} » non reconnue ({c[k].Entete}).");
                var compteur = LigneExcel.Nombre(l.S(c[21]));
                var unite = l.S(c[20]) ?? x?.UniteCompteur;
                if (compteur != null && unite == null) throw new ErreurMetier($"Ligne {l.Numero} : compteur sans unité (renseignez « Unité du compteur »).");
                var annee = LigneExcel.Nombre(l.S(c[10])) is { } an ? (int)an : x?.AnneeFabrication;
                var vie = LigneExcel.Nombre(l.S(c[18])) is { } dv ? (int)dv : x?.DureeVieAnnees;
                var s = new EquipementSaisie(code, designation, depot, familleId, null, l.S(c[5]) ?? x?.Localisation, crit, l.S(c[7]) ?? x?.Fabricant, l.S(c[8]) ?? x?.Modele,
                    l.S(c[9]) ?? x?.NumeroSerie, annee, l.S(c[11]) ?? x?.CaracteristiquesTechniques, l.Date(c[12]) ?? x?.DateAcquisition,
                    refs.Tiers_(l.S(c[13]), l.Numero, "Fournisseur") ?? x?.FournisseurId, x?.FactureAchatId, l.S(c[14]) ?? x?.ReferenceAcquisition,
                    LigneExcel.Nombre(l.S(c[15])) ?? x?.CoutAcquisition ?? 0, l.Date(c[16]) ?? x?.DateMiseEnService, l.Date(c[17]) ?? x?.FinGarantie, vie,
                    LigneExcel.Nombre(l.S(c[19])) ?? x?.ValeurRemplacement ?? 0, unite, x == null ? compteur : null,
                    refs.Employe(l.S(c[22]), l.Numero, "Responsable") ?? x?.ResponsableId, l.S(c[23]) ?? x?.Notes);
                var id = x?.Id; var ancienParent = x?.ParentId; var compteurActuel = x?.Compteur ?? 0;
                ops.Add((l.Numero, x == null, async () =>
                {
                    var fam = s.FamilleId;
                    if (familleACreer != null)
                    {
                        fam = await db.FamillesEquipement.Where(f => f.Libelle == familleACreer || f.Code == familleACreer.ToUpper()).Select(f => (int?)f.Id).FirstOrDefaultAsync();
                        if (fam == null)
                        {
                            var codeF = new string(Xlsx.Normaliser(familleACreer).ToUpperInvariant().Take(12).ToArray());
                            if (codeF.Length == 0) codeF = "FAM";
                            for (var n = 2; await db.FamillesEquipement.AnyAsync(f => f.Code == codeF); n++) codeF = codeF[..Math.Min(codeF.Length, 10)] + n;
                            dynamic rf = await gmao.EnregistrerFamille(null, new FamilleEquipementSaisie(codeF, familleACreer));
                            fam = rf.Id;
                        }
                    }
                    int? parentId = parentCode == null ? ancienParent
                        : await db.Equipements.Where(e => e.Code == parentCode || e.Code == parentCode.ToUpper()).Select(e => (int?)e.Id).FirstOrDefaultAsync()
                          ?? throw new ErreurMetier($"équipement parent {parentCode} introuvable.");
                    dynamic r = await gmao.EnregistrerEquipement(id, s with { FamilleId = fam, ParentId = parentId });
                    if (id != null && compteur != null && compteur > compteurActuel)
                    {
                        db.ChangeTracker.Clear();
                        await gmao.Releve((int)r.Id, new ReleveSaisie(compteur.Value, null, "Import Excel"));
                    }
                }));
            }
            catch (ErreurMetier ex) { ignores++; anomalies.Add(ex.Message); }
        }
        return await Executer("Équipements", lignes.Count, ops, ignores, anomalies, simulation);
    }

    // ═════════════ Parc automobile ═════════════

    public static readonly ColonneModele[] ColonnesVehicule =
    [
        C("Immatriculation", l: 14, o: true, a: "Ex. 123 TU 4567. Une immatriculation existante met la fiche à jour.", al: ["Immat", "Plaque", "Matricule"]),
        C("VIN", l: 20, a: "Numéro de châssis (17 caractères)", al: ["N° de châssis", "Châssis", "Numéro de série"]),
        C("Marque", l: 12, o: true), C("Modèle", l: 14, o: true), C("Finition", l: 12, al: ["Version"]),
        C("Catégorie", l: 12, a: "Tourisme, Utilitaire, Camion, Bus, Moto, Engin, Remorque ou Autre (défaut : Tourisme)", al: ["Genre", "Type"]),
        C("Énergie", l: 12, a: "Essence, Diesel, Hybride, Hybride rechargeable, Électrique, GPL, GNV ou Autre (défaut : Essence)", al: ["Carburant"]),
        C("Site", l: 16, o: true, a: "Code ou libellé du dépôt de rattachement", al: ["Dépôt"]),
        C("Emplacement", l: 16, al: ["Localisation", "Parking"]),
        C("Puissance fiscale", "nombre", 9, al: ["CV", "Puissance"]),
        C("Cylindrée", "nombre", 9), C("Places", "nombre", 7),
        C("PTAC (kg)", "nombre", 9, a: "Poids total autorisé en charge (permis exigé)", al: ["PTAC"]),
        C("Couleur", l: 10),
        C("1re mise en circulation", "date", 14, al: ["Date de première circulation", "Première circulation", "DPMC"]),
        C("N° carte grise", l: 14, al: ["Carte grise"]), C("Carte grise du", "date", 12),
        C("Réservoir (L)", "nombre", 9, al: ["Réservoir"]),
        C("Consommation de référence", "nombre", 10, a: "L/100 km : base des alertes de surconsommation", al: ["Consommation"]),
        C("Propriété", l: 18, a: "Propriété, Crédit-bail, Location longue durée, Location courte durée ou Mise à disposition (défaut : Propriété)", al: ["Mode de détention"]),
        C("Loueur", l: 16, a: "Code ou raison sociale du loueur (véhicule loué)"),
        C("Contrat de location", l: 14),
        C("Début de location", "date", 12), C("Fin de location", "date", 12),
        C("Loyer mensuel", "montant", 12),
        C("Km contractuel", "nombre", 12, a: "Kilométrage prévu au contrat de location"),
        C("Pool", l: 7, a: "Oui : véhicule réservable par les conducteurs"),
        C("Usage personnel", l: 9, a: "Oui / Non"),
        C("Date d'acquisition", "date", 12),
        C("Fournisseur", l: 16, a: "Code ou raison sociale du fournisseur"),
        C("Coût d'acquisition", "montant", 12, al: ["Prix d'achat"]),
        C("Mise en service", "date", 12),
        C("Fin de garantie", "date", 12),
        C("Durée de vie (années)", "nombre", 9),
        C("Kilométrage", "nombre", 12, a: "Création : kilométrage d'entrée. Mise à jour : relevé enregistré s'il est supérieur au compteur.", al: ["Km", "Compteur"]),
        C("Gestionnaire", l: 12, a: "Matricule ou nom de l'employé gestionnaire du véhicule"),
        C("Équipement GMAO", l: 12, a: "Création : code d'un équipement existant à reprendre comme véhicule (sinon créé automatiquement)"),
        C("Notes", l: 30),
    ];

    static readonly ColonneXlsx[] InfosVehicule = [new("État", 10), new("Affectation", 12), new("Conducteur", 20), new("Service affecté", 16)];

    public FeuilleXlsx[] ModeleVehicules() =>
        [new("Véhicules", Entetes(ColonnesVehicule), []), Notice("Parc automobile", ("Véhicules", "Véhicules du parc : une ligne par véhicule (l'équipement GMAO est créé avec).", ColonnesVehicule))];

    public async Task<byte[]> ExporterParc(bool reformes, DateOnly? du, DateOnly? au)
    {
        await Exiger(Modules.Parc, ActionDroit.Lire, p => p.ParcActive, "Parc automobile");
        var ids = await acces.Depots();
        var l = await db.Vehicules.AsNoTracking().Include(v => v.Equipement).Where(v => (ids == null || ids.Contains(v.Equipement!.DepotId)) && (reformes || v.Statut == StatutVehicule.EnService))
            .OrderBy(v => v.Immatriculation).ToListAsync();
        var vis = l.Select(v => v.Id).ToHashSet();
        var immat = l.ToDictionary(v => v.Id, v => v.Immatriculation);
        var depots = await NomsDepots(); var mats = await Matricules(); var tiers = await CodesTiers();
        var noms = await db.Employes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Prenom + " " + e.Nom);
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var affs = (await db.AffectationsVehicule.AsNoTracking().Where(a => a.Fin == null).ToListAsync()).Where(a => vis.Contains(a.VehiculeId)).GroupBy(a => a.VehiculeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Debut).First());
        var lignes = l.Select(v =>
        {
            var e = v.Equipement!; var a = affs.GetValueOrDefault(v.Id);
            return new object?[]
            {
                v.Immatriculation, v.Vin, e.Fabricant, e.Modele, v.Finition, Lib(Categories, v.Categorie), Lib(Energies, v.Energie), N(depots, e.DepotId), e.Localisation,
                v.PuissanceFiscale, v.Cylindree, v.Places, v.Ptac, v.Couleur, v.DatePremiereCirculation, v.NumeroCarteGrise, v.CarteGriseLe, v.Reservoir, v.ConsommationReference,
                Lib(Proprietes, v.Propriete), N(tiers, v.LoueurId), v.ContratLocation, v.DebutLocation, v.FinLocation, v.LoyerMensuel == 0 ? null : v.LoyerMensuel, v.KmContractuel,
                v.Pool, v.UsagePersonnel, e.DateAcquisition, N(tiers, e.FournisseurId), e.CoutAcquisition, e.DateMiseEnService, e.FinGarantie, e.DureeVieAnnees, e.Compteur,
                N(mats, e.ResponsableId), e.Code, v.Notes,
                Lib(StatutsVehicule, v.Statut), a == null ? null : Lib(Affectations, a.Type), N(noms, a?.EmployeId), N(services, a?.ServiceId),
            };
        });
        var t1 = (du ?? new DateOnly(2000, 1, 1)).ToDateTime(TimeOnly.MinValue); var t2 = (au ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MaxValue);
        var d1 = DateOnly.FromDateTime(t1); var d2 = DateOnly.FromDateTime(t2);
        var pleins = (await db.PleinsCarburant.AsNoTracking().Include(p => p.Carte).Where(p => p.Date >= t1 && p.Date <= t2).OrderBy(p => p.Date).ToListAsync()).Where(p => vis.Contains(p.VehiculeId));
        var fPleins = new FeuilleXlsx("Pleins", [new("Date", 14, "date"), new("Immatriculation", 14), new("Kilométrage", 12, "nombre"), new("Litres", 10, "nombre"), new("Prix du litre", 10, "montant"),
            new("Montant", 12, "montant"), new("Plein complet", 9), new("Station", 18), new("Conducteur", 18), new("Paiement", 10), new("Carte", 18), new("Référence", 14), new("Anomalies", 40)],
            pleins.Select(p => new object?[] { p.Date.ToLocalTime(), immat[p.VehiculeId], p.Kilometrage, p.Litres, p.PrixLitre, p.Montant, p.PleinComplet, p.Station, N(noms, p.ConducteurId),
                Lib(ModesPaiement, p.Mode), p.Carte?.Numero, p.Reference, p.Anomalies }));
        var echeances = (await db.EcheancesVehicule.AsNoTracking().OrderBy(x => x.Fin).ToListAsync()).Where(x => vis.Contains(x.VehiculeId));
        var fEch = new FeuilleXlsx("Échéances", [new("Immatriculation", 14), new("Type", 18), new("Libellé", 20), new("Référence", 14), new("Organisme", 16), new("Début", 12, "date"),
            new("Fin", 12, "date"), new("Montant", 12, "montant"), new("Renouvelée", 10)],
            echeances.Select(x => new object?[] { immat[x.VehiculeId], Lib(TypesEcheance, x.Type), x.Libelle, x.Reference, x.Organisme, x.Debut, x.Fin, x.Montant, x.Renouvelee }));
        var assurances = (await db.AssurancesVehicule.AsNoTracking().Include(x => x.Assureur).OrderBy(x => x.Fin).ToListAsync()).Where(x => vis.Contains(x.VehiculeId));
        var fAss = new FeuilleXlsx("Assurances", [new("Immatriculation", 14), new("Assureur", 20), new("Police", 16), new("Formule", 18), new("Début", 12, "date"), new("Fin", 12, "date"),
            new("Prime", 12, "montant"), new("Franchise", 12, "montant"), new("Renouvelée", 10)],
            assurances.Select(x => new object?[] { immat[x.VehiculeId], x.Assureur?.RaisonSociale ?? x.NomAssureur, x.NumeroPolice, Lib(Formules, x.Formule), x.Debut, x.Fin, x.Prime, x.Franchise, x.Renouvelee }));
        var depenses = (await db.DepensesVehicule.AsNoTracking().Where(x => x.Date >= d1 && x.Date <= d2).OrderBy(x => x.Date).ToListAsync()).Where(x => vis.Contains(x.VehiculeId));
        var fDep = new FeuilleXlsx("Dépenses", [new("Date", 12, "date"), new("Immatriculation", 14), new("Nature", 14), new("Libellé", 26), new("Montant", 12, "montant"),
            new("Kilométrage", 12, "nombre"), new("Fournisseur", 14), new("Référence", 14), new("Conducteur", 18), new("À la charge du conducteur", 12)],
            depenses.Select(x => new object?[] { x.Date, immat[x.VehiculeId], Lib(TypesDepense, x.Type), x.Libelle, x.Montant, x.Kilometrage, N(tiers, x.FournisseurId), x.Reference,
                N(noms, x.ConducteurId), x.ImputeeConducteur }));
        var sinistres = (await db.SinistresVehicule.AsNoTracking().Where(x => x.Date >= t1 && x.Date <= t2).OrderBy(x => x.Date).ToListAsync()).Where(x => vis.Contains(x.VehiculeId));
        var fSin = new FeuilleXlsx("Sinistres", [new("Numéro", 14), new("Date", 14, "date"), new("Immatriculation", 14), new("Type", 14), new("Lieu", 18), new("Conducteur", 18),
            new("Responsabilité", 14), new("État", 12), new("Dossier assureur", 16), new("Dégâts", 12, "montant"), new("Franchise", 12, "montant"), new("Indemnité", 12, "montant"),
            new("Retenue conducteur", 12, "montant"), new("Description", 40)],
            sinistres.Select(x => new object?[] { x.Numero, x.Date.ToLocalTime(), immat[x.VehiculeId], Lib(TypesSinistre, x.Type), x.Lieu, N(noms, x.ConducteurId),
                Lib(Responsabilites, x.Responsabilite), Lib(StatutsSinistre, x.Statut), x.NumeroDossier, x.MontantDegats, x.Franchise, x.Indemnite, x.RetenueConducteur, x.Description }));
        return Xlsx.Ecrire([new("Véhicules", Entetes(ColonnesVehicule, InfosVehicule), lignes), fPleins, fEch, fAss, fDep, fSin,
            Notice("Parc automobile", ("Véhicules", "Véhicules du parc. Seule cette feuille est importée ; les autres sont des états.", ColonnesVehicule))]);
    }

    public async Task<ResultatImportExcel> ImporterVehicules(Stream flux, bool mettreAJour, bool simulation)
    {
        await Exiger(Modules.Parc, ActionDroit.Creer, p => p.ParcActive, "Parc automobile");
        var c = ColonnesVehicule;
        var lignes = Lire(flux, "Véhicules", c);
        var refs = await Referentiels();
        var existants = await db.Vehicules.AsNoTracking().Include(v => v.Equipement).ToListAsync();
        var codesEq = await db.Equipements.AsNoTracking().Select(e => new { e.Id, e.Code }).ToListAsync();
        var anomalies = new List<string>(); var ops = new List<(int, bool, Func<Task>)>(); var ignores = 0; var vus = new HashSet<string>();
        foreach (var l in lignes)
        {
            try
            {
                var brute = l.S(c[0]) ?? throw new ErreurMetier($"Ligne {l.Numero} : immatriculation manquante.");
                var immat = ParcCalculs.NormaliserImmatriculation(brute);
                if (!vus.Add(immat)) throw new ErreurMetier($"Ligne {l.Numero} : l'immatriculation {immat} figure deux fois dans le fichier.");
                var vin = l.S(c[1])?.Replace(" ", "").ToUpperInvariant();
                var x = existants.FirstOrDefault(v => v.Immatriculation == immat) ?? (vin == null ? null : existants.FirstOrDefault(v => v.Vin == vin));
                if (x != null && !mettreAJour) { ignores++; continue; }
                if (x?.Statut == StatutVehicule.Reforme) throw new ErreurMetier($"Ligne {l.Numero} : le véhicule {x.Immatriculation} est réformé.");
                var e = x?.Equipement;
                var depot = refs.Depot(l.S(c[7]), l.Numero) ?? e?.DepotId ?? throw new ErreurMetier($"Ligne {l.Numero} : site manquant.");
                foreach (var k in new[] { 14, 16, 22, 23, 28, 31, 32 })
                    if (l.S(c[k]) != null && l.Date(c[k]) == null) throw new ErreurMetier($"Ligne {l.Numero} : date « {l.S(c[k])} » non reconnue ({c[k].Entete}).");
                foreach (var k in new[] { 9, 10, 11, 12, 17, 18, 24, 25, 30, 33, 34 })
                    if (l.S(c[k]) != null && LigneExcel.Nombre(l.S(c[k])) == null) throw new ErreurMetier($"Ligne {l.Numero} : nombre « {l.S(c[k])} » non reconnu ({c[k].Entete}).");
                int? Ent(int k, int? defaut) => LigneExcel.Nombre(l.S(c[k])) is { } n ? (int)n : defaut;
                var cat = Valeur(l.S(c[5]), Categories, c[5].Entete, l.Numero, anomalies, new() { ["voiture"] = CategorieVehicule.Tourisme, ["vp"] = CategorieVehicule.Tourisme,
                    ["vu"] = CategorieVehicule.Utilitaire, ["camionnette"] = CategorieVehicule.Utilitaire, ["poidslourd"] = CategorieVehicule.Camion, ["minibus"] = CategorieVehicule.Bus,
                    ["autocar"] = CategorieVehicule.Bus }) ?? x?.Categorie ?? CategorieVehicule.Tourisme;
                var energie = Valeur(l.S(c[6]), Energies, c[6].Entete, l.Numero, anomalies, new() { ["gasoil"] = EnergieVehicule.Diesel, ["gazole"] = EnergieVehicule.Diesel,
                    ["sansplomb"] = EnergieVehicule.Essence, ["electrique"] = EnergieVehicule.Electrique }) ?? x?.Energie ?? EnergieVehicule.Essence;
                var prop = Valeur(l.S(c[19]), Proprietes, c[19].Entete, l.Numero, anomalies, new() { ["lld"] = ProprieteVehicule.LocationLongueDuree, ["lcd"] = ProprieteVehicule.LocationCourteDuree,
                    ["leasing"] = ProprieteVehicule.CreditBail, ["location"] = ProprieteVehicule.LocationLongueDuree, ["achat"] = ProprieteVehicule.Propriete }) ?? x?.Propriete ?? ProprieteVehicule.Propriete;
                var eqCode = l.S(c[36]);
                int? equipement = null;
                if (x == null && eqCode != null)
                {
                    equipement = codesEq.FirstOrDefault(q => string.Equals(q.Code, eqCode, StringComparison.OrdinalIgnoreCase))?.Id ?? throw new ErreurMetier($"Ligne {l.Numero} : équipement GMAO {eqCode} introuvable.");
                    if (existants.Any(v => v.EquipementId == equipement)) throw new ErreurMetier($"Ligne {l.Numero} : l'équipement {eqCode} est déjà un véhicule du parc.");
                }
                var km = LigneExcel.Nombre(l.S(c[34]));
                var s = new VehiculeSaisie(immat, vin ?? x?.Vin, l.S(c[2]) ?? e?.Fabricant, l.S(c[3]) ?? e?.Modele, l.S(c[4]) ?? x?.Finition, cat, energie, depot,
                    Ent(9, x?.PuissanceFiscale), Ent(10, x?.Cylindree), Ent(11, x?.Places), Ent(12, x?.Ptac), l.S(c[13]) ?? x?.Couleur, l.Date(c[14]) ?? x?.DatePremiereCirculation,
                    l.S(c[15]) ?? x?.NumeroCarteGrise, l.Date(c[16]) ?? x?.CarteGriseLe, LigneExcel.Nombre(l.S(c[17])) ?? x?.Reservoir, LigneExcel.Nombre(l.S(c[18])) ?? x?.ConsommationReference,
                    prop, refs.Tiers_(l.S(c[20]), l.Numero, "Loueur") ?? x?.LoueurId, l.S(c[21]) ?? x?.ContratLocation, l.Date(c[22]) ?? x?.DebutLocation, l.Date(c[23]) ?? x?.FinLocation,
                    LigneExcel.Nombre(l.S(c[24])) ?? x?.LoyerMensuel ?? 0, LigneExcel.Nombre(l.S(c[25])) ?? x?.KmContractuel, l.B(c[26], x?.Pool ?? false), l.B(c[27], x?.UsagePersonnel ?? false),
                    l.Date(c[28]) ?? e?.DateAcquisition, refs.Tiers_(l.S(c[29]), l.Numero, "Fournisseur") ?? e?.FournisseurId, e?.FactureAchatId,
                    LigneExcel.Nombre(l.S(c[30])) ?? e?.CoutAcquisition ?? 0, l.Date(c[31]) ?? e?.DateMiseEnService, l.Date(c[32]) ?? e?.FinGarantie, Ent(33, e?.DureeVieAnnees),
                    x == null ? km : null, l.S(c[8]) ?? e?.Localisation, refs.Employe(l.S(c[35]), l.Numero, "Gestionnaire") ?? e?.ResponsableId, l.S(c[37]) ?? x?.Notes, equipement);
                if (s.Marque == null || s.Modele == null) throw new ErreurMetier($"Ligne {l.Numero} : marque et modèle obligatoires.");
                var id = x?.Id; var compteurActuel = e?.Compteur ?? 0;
                ops.Add((l.Numero, x == null, async () =>
                {
                    dynamic r = await parc.Enregistrer(id, s);
                    if (id != null && km != null && km > compteurActuel)
                    {
                        db.ChangeTracker.Clear();
                        await parc.Releve((int)r.Id, new KmSaisie(km.Value, null, "Import Excel"));
                    }
                }));
            }
            catch (ErreurMetier ex) { ignores++; anomalies.Add(ex.Message); }
        }
        return await Executer("Véhicules", lignes.Count, ops, ignores, anomalies, simulation);
    }
}
