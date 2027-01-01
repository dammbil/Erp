using Erp.Core.Services;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Data;

public class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    public DbSet<Societe> Societes => Set<Societe>();
    public DbSet<Apparence> Apparences => Set<Apparence>();
    public DbSet<ModeleTraite> ModelesTraite => Set<ModeleTraite>();
    public DbSet<Parametres> Parametres => Set<Parametres>();
    public DbSet<Sequence> Sequences => Set<Sequence>();
    public DbSet<TauxTva> TauxTva => Set<TauxTva>();
    public DbSet<ModePaiement> ModesPaiement => Set<ModePaiement>();
    public DbSet<TauxRetenue> TauxRetenue => Set<TauxRetenue>();
    public DbSet<RegleRemise> ReglesRemise => Set<RegleRemise>();
    public DbSet<FormeJuridique> FormesJuridiques => Set<FormeJuridique>();
    public DbSet<PaysReference> PaysReferences => Set<PaysReference>();
    public DbSet<OrdreServiceChantier> OrdresServiceChantier => Set<OrdreServiceChantier>();
    public DbSet<IndexPrix> IndexPrix => Set<IndexPrix>();
    public DbSet<ValeurIndexPrix> ValeursIndexPrix => Set<ValeurIndexPrix>();
    public DbSet<TermeRevision> TermesRevision => Set<TermeRevision>();
    public DbSet<OuvrageBtp> OuvragesBtp => Set<OuvrageBtp>();
    public DbSet<ComposantOuvrage> ComposantsOuvrage => Set<ComposantOuvrage>();
    public DbSet<PointageChantier> PointagesChantier => Set<PointageChantier>();
    public DbSet<DependanceTache> DependancesTache => Set<DependanceTache>();
    public DbSet<ContratSousTraitance> ContratsSousTraitance => Set<ContratSousTraitance>();
    public DbSet<SituationSousTraitance> SituationsSousTraitance => Set<SituationSousTraitance>();
    public DbSet<AttachementChantier> AttachementsChantier => Set<AttachementChantier>();
    public DbSet<LigneMetre> LignesMetre => Set<LigneMetre>();
    public DbSet<GouvernoratReference> GouvernoratsReference => Set<GouvernoratReference>();
    public DbSet<VilleReference> VillesReference => Set<VilleReference>();
    public DbSet<RegimeFiscal> RegimesFiscaux => Set<RegimeFiscal>();
    public DbSet<Banque> Banques => Set<Banque>();
    public DbSet<ConditionPaiement> ConditionsPaiement => Set<ConditionPaiement>();
    public DbSet<Unite> Unites => Set<Unite>();
    public DbSet<Famille> Familles => Set<Famille>();
    public DbSet<Utilisateur> Utilisateurs => Set<Utilisateur>();
    public DbSet<Profil> Profils => Set<Profil>();
    public DbSet<ProfilDroit> ProfilDroits => Set<ProfilDroit>();

    public DbSet<Tier> Tiers => Set<Tier>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<CompteBancaire> ComptesBancaires => Set<CompteBancaire>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<PrixTier> PrixTiers => Set<PrixTier>();

    public DbSet<Document> Documents => Set<Document>();
    public DbSet<LigneDocument> LignesDocument => Set<LigneDocument>();
    public DbSet<Reglement> Reglements => Set<Reglement>();
    public DbSet<Imputation> Imputations => Set<Imputation>();
    public DbSet<Traite> Traites => Set<Traite>();
    public DbSet<FactureElectronique> FacturesElectroniques => Set<FactureElectronique>();
    public DbSet<JournalEfacture> JournalEfacture => Set<JournalEfacture>();

    // Stock
    public DbSet<Attribut> Attributs => Set<Attribut>();
    public DbSet<AttributValeur> AttributValeurs => Set<AttributValeur>();
    public DbSet<ArticleAttribut> ArticleAttributs => Set<ArticleAttribut>();
    public DbSet<ArticleVarianteValeur> ArticleVarianteValeurs => Set<ArticleVarianteValeur>();
    public DbSet<Depot> Depots => Set<Depot>();
    public DbSet<Caisse> Caisses => Set<Caisse>();
    public DbSet<DemandeTransfert> DemandesTransfert => Set<DemandeTransfert>();
    public DbSet<LigneDemandeTransfert> LignesDemandeTransfert => Set<LigneDemandeTransfert>();
    public DbSet<ArticleFournisseur> ArticleFournisseurs => Set<ArticleFournisseur>();
    public DbSet<BordereauRemise> Bordereaux => Set<BordereauRemise>();
    public DbSet<LigneBordereau> LignesBordereau => Set<LigneBordereau>();
    public DbSet<TicketPos> TicketsPos => Set<TicketPos>();
    public DbSet<SessionPos> SessionsPos => Set<SessionPos>();
    public DbSet<SessionPosMode> SessionsPosModes => Set<SessionPosMode>();
    public DbSet<LigneTicket> LignesTicket => Set<LigneTicket>();
    public DbSet<PaiementTicket> PaiementsTicket => Set<PaiementTicket>();
    public DbSet<TableRestauration> TablesRestauration => Set<TableRestauration>();
    public DbSet<CarteRestauration> CarteRestauration => Set<CarteRestauration>();
    public DbSet<CommandeRestauration> CommandesRestauration => Set<CommandeRestauration>();
    public DbSet<LigneCommandeRestauration> LignesCommandesRestauration => Set<LigneCommandeRestauration>();
    public DbSet<Chantier> Chantiers => Set<Chantier>();
    public DbSet<LotChantier> LotsChantier => Set<LotChantier>();
    public DbSet<TacheChantier> TachesChantier => Set<TacheChantier>();
    public DbSet<JournalChantier> JournalChantier => Set<JournalChantier>();
    public DbSet<DepenseChantier> DepensesChantier => Set<DepenseChantier>();
    public DbSet<ConsommationChantier> ConsommationsChantier => Set<ConsommationChantier>();
    public DbSet<LigneConsommationChantier> LignesConsommationChantier => Set<LigneConsommationChantier>();
    public DbSet<PieceChantier> PiecesChantier => Set<PieceChantier>();
    public DbSet<PosteMarche> PostesMarche => Set<PosteMarche>();
    public DbSet<AvenantChantier> AvenantsChantier => Set<AvenantChantier>();
    public DbSet<SituationTravaux> SituationsTravaux => Set<SituationTravaux>();
    public DbSet<LigneSituation> LignesSituation => Set<LigneSituation>();
    public DbSet<ReserveChantier> ReservesChantier => Set<ReserveChantier>();
    public DbSet<CautionChantier> CautionsChantier => Set<CautionChantier>();
    public DbSet<FamilleEquipement> FamillesEquipement => Set<FamilleEquipement>();
    public DbSet<Equipement> Equipements => Set<Equipement>();
    public DbSet<PieceRechangeEquipement> PiecesRechangeEquipement => Set<PieceRechangeEquipement>();
    public DbSet<ReleveCompteur> RelevesCompteur => Set<ReleveCompteur>();
    public DbSet<CodeDefaillance> CodesDefaillance => Set<CodeDefaillance>();
    public DbSet<PlanMaintenance> PlansMaintenance => Set<PlanMaintenance>();
    public DbSet<TachePlanMaintenance> TachesPlanMaintenance => Set<TachePlanMaintenance>();
    public DbSet<PiecePlanMaintenance> PiecesPlanMaintenance => Set<PiecePlanMaintenance>();
    public DbSet<DemandeIntervention> DemandesIntervention => Set<DemandeIntervention>();
    public DbSet<OrdreTravail> OrdresTravail => Set<OrdreTravail>();
    public DbSet<ConnexionEquipement> ConnexionsEquipement => Set<ConnexionEquipement>();
    public DbSet<CategorieImmobilisation> CategoriesImmobilisation => Set<CategorieImmobilisation>();
    public DbSet<Immobilisation> Immobilisations => Set<Immobilisation>();
    public DbSet<ElementCoutImmobilisation> ElementsCoutImmobilisation => Set<ElementCoutImmobilisation>();
    public DbSet<EvenementImmobilisation> EvenementsImmobilisation => Set<EvenementImmobilisation>();
    public DbSet<LotDotations> LotsDotations => Set<LotDotations>();
    public DbSet<DotationImmobilisation> DotationsImmobilisation => Set<DotationImmobilisation>();
    public DbSet<InventaireImmobilisations> InventairesImmobilisations => Set<InventaireImmobilisations>();
    public DbSet<LigneInventaireImmobilisation> LignesInventaireImmobilisation => Set<LigneInventaireImmobilisation>();
    public DbSet<Vehicule> Vehicules => Set<Vehicule>();
    public DbSet<AffectationVehicule> AffectationsVehicule => Set<AffectationVehicule>();
    public DbSet<PermisConduire> PermisConduire => Set<PermisConduire>();
    public DbSet<CarteCarburant> CartesCarburant => Set<CarteCarburant>();
    public DbSet<PleinCarburant> PleinsCarburant => Set<PleinCarburant>();
    public DbSet<EcheanceVehicule> EcheancesVehicule => Set<EcheanceVehicule>();
    public DbSet<AssuranceVehicule> AssurancesVehicule => Set<AssuranceVehicule>();
    public DbSet<SinistreVehicule> SinistresVehicule => Set<SinistreVehicule>();
    public DbSet<DepenseVehicule> DepensesVehicule => Set<DepenseVehicule>();
    public DbSet<ReservationVehicule> ReservationsVehicule => Set<ReservationVehicule>();
    public DbSet<EvenementVehicule> EvenementsVehicule => Set<EvenementVehicule>();
    public DbSet<RegleAlarme> ReglesAlarme => Set<RegleAlarme>();
    public DbSet<EvenementEquipement> EvenementsEquipement => Set<EvenementEquipement>();
    public DbSet<TacheOrdreTravail> TachesOrdreTravail => Set<TacheOrdreTravail>();
    public DbSet<MainOeuvreOrdreTravail> MainOeuvreOrdreTravail => Set<MainOeuvreOrdreTravail>();
    public DbSet<PieceOrdreTravail> PiecesOrdreTravail => Set<PieceOrdreTravail>();
    public DbSet<CoutExterneOrdreTravail> CoutsExternesOrdreTravail => Set<CoutExterneOrdreTravail>();
    public DbSet<AxeAnalytique> AxesAnalytiques => Set<AxeAnalytique>();
    public DbSet<CentreAnalytique> CentresAnalytiques => Set<CentreAnalytique>();
    public DbSet<CompteAnalytique> ComptesAnalytiques => Set<CompteAnalytique>();
    public DbSet<CleAnalytique> ClesAnalytiques => Set<CleAnalytique>();
    public DbSet<LigneCleAnalytique> LignesClesAnalytiques => Set<LigneCleAnalytique>();
    public DbSet<PeriodeAnalytique> PeriodesAnalytiques => Set<PeriodeAnalytique>();
    public DbSet<PieceAnalytique> PiecesAnalytiques => Set<PieceAnalytique>();
    public DbSet<JournalAssistant> JournalAssistant => Set<JournalAssistant>();
    public DbSet<RaccourciAssistant> RaccourcisAssistant => Set<RaccourciAssistant>();
    public DbSet<MessageAssistant> MessagesAssistant => Set<MessageAssistant>();
    public DbSet<CompteComptable> ComptesComptables => Set<CompteComptable>();
    public DbSet<JournalComptable> JournauxComptables => Set<JournalComptable>();
    public DbSet<ExerciceComptable> ExercicesComptables => Set<ExerciceComptable>();
    public DbSet<EcritureComptable> Ecritures => Set<EcritureComptable>();
    public DbSet<LigneEcriture> LignesEcriture => Set<LigneEcriture>();
    public DbSet<ParametresComptables> ParametresComptables => Set<ParametresComptables>();
    public DbSet<LignePieceAnalytique> LignesPiecesAnalytiques => Set<LignePieceAnalytique>();
    public DbSet<BudgetAnalytique> BudgetsAnalytiques => Set<BudgetAnalytique>();
    public DbSet<ModeleEtiquette> ModelesEtiquette => Set<ModeleEtiquette>();
    public DbSet<CaisseUtilisateur> CaissesUtilisateurs => Set<CaisseUtilisateur>();
    public DbSet<CompteBanque> ComptesBanque => Set<CompteBanque>();
    public DbSet<MouvementCaisse> MouvementsCaisse => Set<MouvementCaisse>();
    public DbSet<MouvementBanque> MouvementsBanque => Set<MouvementBanque>();
    public DbSet<ModificationTicket> ModificationsTicket => Set<ModificationTicket>();
    public DbSet<PosteTravail> PostesTravail => Set<PosteTravail>();
    public DbSet<Nomenclature> Nomenclatures => Set<Nomenclature>();
    public DbSet<ComposantNomenclature> ComposantsNomenclature => Set<ComposantNomenclature>();
    public DbSet<OperationNomenclature> OperationsNomenclature => Set<OperationNomenclature>();
    public DbSet<OrdreFabrication> OrdresFabrication => Set<OrdreFabrication>();
    public DbSet<ComposantOf> ComposantsOf => Set<ComposantOf>();
    public DbSet<OperationOf> OperationsOf => Set<OperationOf>();
    public DbSet<TempsOf> TempsOf => Set<TempsOf>();
    public DbSet<FraisOf> FraisOf => Set<FraisOf>();
    public DbSet<ParametresRh> ParametresRh => Set<ParametresRh>();
    public DbSet<ModeleDocumentRh> ModelesDocumentsRh => Set<ModeleDocumentRh>();
    public DbSet<ServiceRh> ServicesRh => Set<ServiceRh>();
    public DbSet<FonctionRh> FonctionsRh => Set<FonctionRh>();
    public DbSet<Employe> Employes => Set<Employe>();
    public DbSet<AyantDroit> AyantsDroit => Set<AyantDroit>();
    public DbSet<ContratTravail> ContratsTravail => Set<ContratTravail>();
    public DbSet<HoraireTravail> HorairesTravail => Set<HoraireTravail>();
    public DbSet<PlanningType> PlanningsType => Set<PlanningType>();
    public DbSet<JourPlanningType> JoursPlanningType => Set<JourPlanningType>();
    public DbSet<AffectationPlanning> AffectationsPlanning => Set<AffectationPlanning>();
    public DbSet<JourFerie> JoursFeries => Set<JourFerie>();
    public DbSet<Pointeuse> Pointeuses => Set<Pointeuse>();
    public DbSet<CommandePointeuse> CommandesPointeuse => Set<CommandePointeuse>();
    public DbSet<Pointage> Pointages => Set<Pointage>();
    public DbSet<TypeAbsence> TypesAbsence => Set<TypeAbsence>();
    public DbSet<DemandeAbsence> DemandesAbsence => Set<DemandeAbsence>();
    public DbSet<AjustementConges> AjustementsConges => Set<AjustementConges>();
    public DbSet<PresenceJour> PresencesJour => Set<PresenceJour>();
    public DbSet<ClotureMoisPresence> CloturesPresence => Set<ClotureMoisPresence>();
    public DbSet<ParametresPaie> ParametresPaie => Set<ParametresPaie>();
    public DbSet<RubriquePaie> RubriquesPaie => Set<RubriquePaie>();
    public DbSet<ElementFixePaie> ElementsFixesPaie => Set<ElementFixePaie>();
    public DbSet<ElementVariablePaie> ElementsVariablesPaie => Set<ElementVariablePaie>();
    public DbSet<PretSalarie> PretsSalaries => Set<PretSalarie>();
    public DbSet<RemboursementPret> RemboursementsPret => Set<RemboursementPret>();
    public DbSet<CessionSalaire> CessionsSalaire => Set<CessionSalaire>();
    public DbSet<HeuresSupSaisie> HeuresSupSaisies => Set<HeuresSupSaisie>();
    public DbSet<SanctionDisciplinaire> SanctionsDisciplinaires => Set<SanctionDisciplinaire>();
    public DbSet<DemandeEmploye> DemandesEmploye => Set<DemandeEmploye>();
    public DbSet<HistoriqueSalaire> HistoriquesSalaire => Set<HistoriqueSalaire>();
    public DbSet<PeriodePaie> PeriodesPaie => Set<PeriodePaie>();
    public DbSet<BulletinPaie> BulletinsPaie => Set<BulletinPaie>();
    public DbSet<LigneBulletin> LignesBulletin => Set<LigneBulletin>();
    public DbSet<TransfertTresorerie> TransfertsTresorerie => Set<TransfertTresorerie>();
    public DbSet<OrdrePaiement> OrdresPaiement => Set<OrdrePaiement>();
    public DbSet<ClotureCaisse> CloturesCaisse => Set<ClotureCaisse>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<UtilisateurDepot> UtilisateurDepots => Set<UtilisateurDepot>();
    public DbSet<UtilisateurProfil> UtilisateurProfils => Set<UtilisateurProfil>();
    public DbSet<ArticleDepot> ArticleDepots => Set<ArticleDepot>();
    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<NumeroSerie> NumerosSerie => Set<NumeroSerie>();
    public DbSet<StockLigne> Stocks => Set<StockLigne>();
    public DbSet<MouvementStock> Mouvements => Set<MouvementStock>();
    public DbSet<MotifAjustement> MotifsAjustement => Set<MotifAjustement>();
    public DbSet<Inventaire> Inventaires => Set<Inventaire>();
    public DbSet<InventaireLigne> InventaireLignes => Set<InventaireLigne>();
    public DbSet<BonCommande> BonsCommande => Set<BonCommande>();
    public DbSet<LigneBonCommande> LignesBonCommande => Set<LigneBonCommande>();
    public DbSet<Reception> Receptions => Set<Reception>();
    public DbSet<LigneReception> LignesReception => Set<LigneReception>();
    public DbSet<FactureAchat> FacturesAchat => Set<FactureAchat>();
    public DbSet<LigneFactureAchat> LignesFactureAchat => Set<LigneFactureAchat>();
    public DbSet<CategorieCharge> CategoriesCharge => Set<CategorieCharge>();
    public DbSet<EcheanceAchat> EcheancesAchat => Set<EcheanceAchat>();
    public DbSet<ModeleCharge> ModelesCharge => Set<ModeleCharge>();
    public DbSet<LigneModeleCharge> LignesModeleCharge => Set<LigneModeleCharge>();
    public DbSet<PieceJointe> PiecesJointes => Set<PieceJointe>();
    public DbSet<PaiementFournisseur> PaiementsFournisseur => Set<PaiementFournisseur>();
    public DbSet<ImputationAchat> ImputationsAchat => Set<ImputationAchat>();
    public DbSet<CertificatRetenue> CertificatsRetenue => Set<CertificatRetenue>();
    public DbSet<LigneCertificat> LignesCertificat => Set<LigneCertificat>();
    public DbSet<DepotTej> DepotsTej => Set<DepotTej>();
    public DbSet<BonStock> BonsStock => Set<BonStock>();
    public DbSet<LigneBonStock> LignesBonStock => Set<LigneBonStock>();
    public DbSet<ContratLocation> ContratsLocation => Set<ContratLocation>();
    public DbSet<CategorieContrat> CategoriesContrat => Set<CategorieContrat>();
    public DbSet<ClauseContrat> ClausesContrat => Set<ClauseContrat>();
    public DbSet<ModeleContrat> ModelesContrat => Set<ModeleContrat>();
    public DbSet<ContratCommercial> ContratsCommerciaux => Set<ContratCommercial>();
    public DbSet<ArticleContrat> ArticlesContrat => Set<ArticleContrat>();
    public DbSet<VersionContrat> VersionsContrat => Set<VersionContrat>();
    public DbSet<EcheanceContrat> EcheancesContrat => Set<EcheanceContrat>();
    public DbSet<ModeleMessage> ModelesMessage => Set<ModeleMessage>();
    public DbSet<MessageCommunication> MessagesCommunication => Set<MessageCommunication>();
    public DbSet<PieceJointeMessage> PiecesJointesMessage => Set<PieceJointeMessage>();
    public DbSet<LigneContratLocation> LignesContratLocation => Set<LigneContratLocation>();
    public DbSet<FactureLocation> FacturesLocation => Set<FactureLocation>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 3);
        b.Properties<decimal?>().HavePrecision(18, 3);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<JournalAssistant>(e =>
        {
            e.HasIndex(x => new { x.Utilisateur, x.Date }); e.HasIndex(x => x.Date);
            e.Property(x => x.Question).HasMaxLength(500); e.Property(x => x.Utilisateur).HasMaxLength(100);
            e.Property(x => x.Outil).HasMaxLength(60); e.Property(x => x.Source).HasMaxLength(20); e.Property(x => x.Erreur).HasMaxLength(1000);
        });
        m.Entity<Chantier>().Property(x => x.RevisionPartFixe).HasPrecision(9, 4);
        m.Entity<SituationTravaux>().Property(x => x.CoefficientRevision).HasPrecision(9, 4);
        m.Entity<OuvrageBtp>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Designation).HasMaxLength(500);
            e.Property(x => x.CoefficientVente).HasPrecision(9, 4);
            e.HasMany(x => x.Composants).WithOne().HasForeignKey(c => c.OuvrageId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<ComposantOuvrage>(e => { e.Property(x => x.Quantite).HasPrecision(18, 4); e.Property(x => x.Designation).HasMaxLength(300); });
        m.Entity<PointageChantier>(e =>
        {
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ChantierId, x.Date }); e.Property(x => x.Ressource).HasMaxLength(200);
        });
        m.Entity<DependanceTache>(e =>
        {
            e.HasOne<TacheChantier>().WithMany().HasForeignKey(x => x.PredecesseurId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<TacheChantier>().WithMany().HasForeignKey(x => x.SuccesseurId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PredecesseurId, x.SuccesseurId }).IsUnique(); e.HasIndex(x => x.ChantierId);
        });
        m.Entity<ContratSousTraitance>(e =>
        {
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique(); e.Property(x => x.Numero).HasMaxLength(30);
            e.Property(x => x.Objet).HasMaxLength(500); e.Property(x => x.SousTraitantNom).HasMaxLength(250);
        });
        m.Entity<SituationSousTraitance>(e =>
        {
            e.HasOne<ContratSousTraitance>().WithMany().HasForeignKey(x => x.ContratId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ContratId, x.Numero }).IsUnique();
        });
        m.Entity<AttachementChantier>(e =>
        {
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique(); e.Property(x => x.Objet).HasMaxLength(300);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(l => l.AttachementId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<LigneMetre>(e =>
        {
            e.HasOne<PosteMarche>().WithMany().HasForeignKey(x => x.PosteId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Nombre).HasPrecision(18, 3); e.Property(x => x.Localisation).HasMaxLength(200);
        });
        m.Entity<OrdreServiceChantier>(e =>
        {
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique(); e.Property(x => x.Objet).HasMaxLength(500);
        });
        m.Entity<IndexPrix>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); e.Property(x => x.Libelle).HasMaxLength(200);
            e.HasMany(x => x.Valeurs).WithOne().HasForeignKey(v => v.IndexPrixId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<ValeurIndexPrix>(e => { e.HasIndex(x => new { x.IndexPrixId, x.Mois }).IsUnique(); e.Property(x => x.Valeur).HasPrecision(18, 4); });
        m.Entity<TermeRevision>(e =>
        {
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Index).WithMany().HasForeignKey(x => x.IndexPrixId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ChantierId, x.IndexPrixId }).IsUnique(); e.Property(x => x.Coefficient).HasPrecision(9, 4);
        });
        m.Entity<PaysReference>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(2); e.Property(x => x.Nom).HasMaxLength(100);
            e.HasMany(x => x.Gouvernorats).WithOne().HasForeignKey(g => g.PaysId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<GouvernoratReference>(e =>
        {
            e.HasIndex(x => new { x.PaysId, x.Nom }).IsUnique(); e.Property(x => x.Nom).HasMaxLength(100);
            e.HasMany(x => x.Villes).WithOne().HasForeignKey(v => v.GouvernoratId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<VilleReference>(e => { e.HasIndex(x => new { x.GouvernoratId, x.Nom }).IsUnique(); e.Property(x => x.Nom).HasMaxLength(100); e.Property(x => x.CodePostal).HasMaxLength(10); });
        m.Entity<CompteComptable>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); e.Property(x => x.Libelle).HasMaxLength(200); });
        m.Entity<JournalComptable>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(10); });
        m.Entity<ExerciceComptable>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); });
        m.Entity<EcritureComptable>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => x.CleSource).IsUnique(); e.HasIndex(x => new { x.ExerciceId, x.Date });
            e.HasIndex(x => new { x.Source, x.SourceId });
            e.Property(x => x.CleSource).HasMaxLength(80); e.Property(x => x.Libelle).HasMaxLength(250); e.Property(x => x.Source).HasMaxLength(30);
            e.HasOne(x => x.Journal).WithMany().HasForeignKey(x => x.JournalId);
            e.HasOne<ExerciceComptable>().WithMany().HasForeignKey(x => x.ExerciceId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.EcritureId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<LigneEcriture>(e =>
        {
            e.HasIndex(x => new { x.CompteId, x.EcritureId }); e.HasIndex(x => x.Lettrage); e.HasIndex(x => x.TierId);
            e.Property(x => x.Libelle).HasMaxLength(250); e.Property(x => x.CompteCode).HasMaxLength(20); e.Property(x => x.Lettrage).HasMaxLength(20);
            e.HasOne<CompteComptable>().WithMany().HasForeignKey(x => x.CompteId);
        });
        m.Entity<MessageAssistant>(e =>
        {
            e.HasIndex(x => new { x.Utilisateur, x.Id }); e.Property(x => x.Utilisateur).HasMaxLength(100);
            e.Property(x => x.Question).HasMaxLength(500); e.Property(x => x.Outil).HasMaxLength(60); e.Property(x => x.Recherche).HasMaxLength(120);
        });
        m.Entity<RaccourciAssistant>(e =>
        {
            e.HasIndex(x => x.Cle).IsUnique(); e.Property(x => x.Cle).HasMaxLength(300);
            e.Property(x => x.Outil).HasMaxLength(60); e.Property(x => x.Recherche).HasMaxLength(120);
        });
        m.Entity<AxeAnalytique>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Libelle).HasMaxLength(200);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<CentreAnalytique>(e =>
        {
            e.HasIndex(x => new { x.AxeId, x.Code }).IsUnique(); e.HasIndex(x => x.DepotId);
            e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Libelle).HasMaxLength(200);
            e.HasOne<AxeAnalytique>().WithMany().HasForeignKey(x => x.AxeId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<CompteAnalytique>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(12); e.Property(x => x.Libelle).HasMaxLength(200);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<CleAnalytique>(e =>
        {
            e.HasIndex(x => new { x.AxeId, x.DepotId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Libelle).HasMaxLength(200);
            e.HasOne<AxeAnalytique>().WithMany().HasForeignKey(x => x.AxeId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasMany(x => x.Repartition).WithOne().HasForeignKey(x => x.CleId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<LigneCleAnalytique>(e =>
        {
            e.HasIndex(x => new { x.CleId, x.CentreId }).IsUnique();
            e.HasOne<CentreAnalytique>().WithMany().HasForeignKey(x => x.CentreId);
        });
        m.Entity<PeriodeAnalytique>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Debut, x.Fin });
            e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Libelle).HasMaxLength(200);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<PieceAnalytique>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => x.CleSource).IsUnique();
            e.HasIndex(x => x.ExtourneDeId).IsUnique(); e.HasIndex(x => x.ExtourneeParId).IsUnique();
            e.HasIndex(x => new { x.PeriodeId, x.AxeId, x.DepotId, x.Statut });
            e.HasIndex(x => new { x.TypeSource, x.SourceId });
            e.Property(x => x.CleSource).HasMaxLength(100); e.Property(x => x.Libelle).HasMaxLength(200);
            e.Property(x => x.Reference).HasMaxLength(200); e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.MotifExtourne).HasMaxLength(1000);
            e.HasOne<PeriodeAnalytique>().WithMany().HasForeignKey(x => x.PeriodeId);
            e.HasOne<AxeAnalytique>().WithMany().HasForeignKey(x => x.AxeId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne<CompteAnalytique>().WithMany().HasForeignKey(x => x.CompteId);
            e.HasOne<PieceAnalytique>().WithMany().HasForeignKey(x => x.ExtourneDeId);
            e.HasOne<PieceAnalytique>().WithMany().HasForeignKey(x => x.ExtourneeParId);
            e.HasMany(x => x.Repartition).WithOne().HasForeignKey(x => x.PieceId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<LignePieceAnalytique>(e =>
        {
            e.HasIndex(x => new { x.PieceId, x.CentreId }).IsUnique();
            e.HasOne<CentreAnalytique>().WithMany().HasForeignKey(x => x.CentreId);
        });
        m.Entity<BudgetAnalytique>(e =>
        {
            e.HasIndex(x => new { x.PeriodeId, x.CentreId, x.Nature }).IsUnique();
            e.HasOne<PeriodeAnalytique>().WithMany().HasForeignKey(x => x.PeriodeId);
            e.HasOne<CentreAnalytique>().WithMany().HasForeignKey(x => x.CentreId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        // GMAO
        m.Entity<FamilleEquipement>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.Libelle).HasMaxLength(200); });
        m.Entity<Equipement>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.DepotId, x.Statut }); e.HasIndex(x => x.ParentId); e.HasIndex(x => x.FamilleId);
            e.Property(x => x.Code).HasMaxLength(40); e.Property(x => x.Designation).HasMaxLength(200);
            e.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne<FactureAchat>().WithMany().HasForeignKey(x => x.FactureAchatId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<PieceRechangeEquipement>(e => { e.HasIndex(x => new { x.EquipementId, x.ArticleId }).IsUnique(); e.HasOne<Equipement>().WithMany().HasForeignKey(x => x.EquipementId); });
        m.Entity<ReleveCompteur>(e => { e.HasIndex(x => new { x.EquipementId, x.Date }); e.HasOne<Equipement>().WithMany().HasForeignKey(x => x.EquipementId); });
        m.Entity<CodeDefaillance>(e => { e.HasIndex(x => new { x.Type, x.Code }).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); e.Property(x => x.Libelle).HasMaxLength(200); });
        m.Entity<PlanMaintenance>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Actif, x.ProchaineDate }); e.HasIndex(x => x.EquipementId);
            e.HasMany(x => x.Taches).WithOne().HasForeignKey(x => x.PlanMaintenanceId);
            e.HasMany(x => x.Pieces).WithOne().HasForeignKey(x => x.PlanMaintenanceId);
            e.HasOne<Employe>().WithMany().HasForeignKey(x => x.TechnicienId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<DemandeIntervention>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.Statut, x.Date }); e.HasIndex(x => x.EquipementId);
            e.HasOne<OrdreTravail>().WithMany().HasForeignKey(x => x.OrdreTravailId);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.ModeDefaillanceId);
        });
        m.Entity<OrdreTravail>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.Statut, x.DatePrevue }); e.HasIndex(x => new { x.EquipementId, x.Statut });
            e.HasIndex(x => x.PlanId); e.HasIndex(x => x.TechnicienId);
            e.HasOne<DemandeIntervention>().WithMany().HasForeignKey(x => x.DemandeId);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.ModeDefaillanceId);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.CauseDefaillanceId);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.MecanismeDefaillanceId);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.ActionId);
            e.HasMany(x => x.Taches).WithOne().HasForeignKey(x => x.OrdreTravailId);
            e.HasMany(x => x.MainOeuvre).WithOne().HasForeignKey(x => x.OrdreTravailId);
            e.HasMany(x => x.Pieces).WithOne().HasForeignKey(x => x.OrdreTravailId);
            e.HasMany(x => x.CoutsExternes).WithOne().HasForeignKey(x => x.OrdreTravailId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<PieceOrdreTravail>(e => { e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId); });
        // Parc automobile
        m.Entity<Vehicule>(e =>
        {
            e.HasIndex(x => x.Immatriculation).IsUnique(); e.HasIndex(x => x.Vin).IsUnique(); e.HasIndex(x => x.EquipementId).IsUnique();
            e.Property(x => x.Immatriculation).HasMaxLength(30); e.Property(x => x.Vin).HasMaxLength(17); e.Property(x => x.Finition).HasMaxLength(120);
            e.Property(x => x.Couleur).HasMaxLength(40); e.Property(x => x.NumeroCarteGrise).HasMaxLength(40); e.Property(x => x.ContratLocation).HasMaxLength(80);
            e.HasOne(x => x.Equipement).WithMany().HasForeignKey(x => x.EquipementId);
            e.HasOne(x => x.Loueur).WithMany().HasForeignKey(x => x.LoueurId);
            e.HasOne<Tier>().WithMany().HasForeignKey(x => x.AcheteurId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<AffectationVehicule>(e => { e.HasIndex(x => new { x.VehiculeId, x.Debut }); e.HasIndex(x => x.EmployeId);
            e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId);
            e.HasOne<ServiceRh>().WithMany().HasForeignKey(x => x.ServiceId); });
        m.Entity<PermisConduire>(e => { e.HasIndex(x => x.EmployeId).IsUnique(); e.Property(x => x.Numero).HasMaxLength(40); e.Property(x => x.Categories).HasMaxLength(60);
            e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId); });
        m.Entity<OrdrePaiement>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => x.Statut); e.HasIndex(x => x.PretSalarieId); e.HasIndex(x => x.BulletinPaieId); e.HasIndex(x => x.DemandeEmployeId);
            e.Property(x => x.Beneficiaire).HasMaxLength(200); e.Property(x => x.Motif).HasMaxLength(300);
            e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Caisse).WithMany().HasForeignKey(x => x.CaisseId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CompteBanque).WithMany().HasForeignKey(x => x.CompteBanqueId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<ModeleDocumentRh>(e => { e.Property(x => x.Libelle).HasMaxLength(120); e.Property(x => x.NomFichier).HasMaxLength(200); e.HasIndex(x => x.Type); });
        m.Entity<CarteCarburant>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.Property(x => x.Numero).HasMaxLength(40); e.Property(x => x.Fournisseur).HasMaxLength(80);
            e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); e.HasOne<Employe>().WithMany().HasForeignKey(x => x.EmployeId); });
        m.Entity<PleinCarburant>(e => { e.HasIndex(x => new { x.VehiculeId, x.Date }); e.HasIndex(x => x.Reference);
            e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); e.HasOne(x => x.Conducteur).WithMany().HasForeignKey(x => x.ConducteurId);
            e.HasOne(x => x.Carte).WithMany().HasForeignKey(x => x.CarteId); e.Property(x => x.Station).HasMaxLength(120); e.Property(x => x.Reference).HasMaxLength(80); });
        m.Entity<EcheanceVehicule>(e => { e.HasIndex(x => new { x.VehiculeId, x.Type, x.Fin }); e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); });
        m.Entity<AssuranceVehicule>(e => { e.HasIndex(x => new { x.VehiculeId, x.Fin }); e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId);
            e.HasOne(x => x.Assureur).WithMany().HasForeignKey(x => x.AssureurId); e.Property(x => x.NumeroPolice).HasMaxLength(60); });
        m.Entity<SinistreVehicule>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.VehiculeId, x.Date });
            e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); e.HasOne(x => x.Conducteur).WithMany().HasForeignKey(x => x.ConducteurId);
            e.HasOne(x => x.Assurance).WithMany().HasForeignKey(x => x.AssuranceId); e.HasOne<DemandeIntervention>().WithMany().HasForeignKey(x => x.DemandeInterventionId);
            e.Property(x => x.Version).IsConcurrencyToken(); });
        m.Entity<DepenseVehicule>(e => { e.HasIndex(x => new { x.VehiculeId, x.Date }); e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId);
            e.HasOne(x => x.Fournisseur).WithMany().HasForeignKey(x => x.FournisseurId); e.HasOne(x => x.Conducteur).WithMany().HasForeignKey(x => x.ConducteurId);
            e.HasOne<FactureAchat>().WithMany().HasForeignKey(x => x.FactureAchatId); e.Property(x => x.Libelle).HasMaxLength(250); });
        m.Entity<ReservationVehicule>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.VehiculeId, x.Debut }); e.HasIndex(x => x.Demandeur);
            e.HasOne(x => x.Vehicule).WithMany().HasForeignKey(x => x.VehiculeId); e.HasOne(x => x.Conducteur).WithMany().HasForeignKey(x => x.ConducteurId); });
        m.Entity<EvenementVehicule>(e => { e.HasIndex(x => new { x.VehiculeId, x.Date }); e.HasOne<Vehicule>().WithMany().HasForeignKey(x => x.VehiculeId);
            e.Property(x => x.Libelle).HasMaxLength(500); });

        m.Entity<CategorieImmobilisation>(e => { e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); e.Property(x => x.Libelle).HasMaxLength(200);
            e.Property(x => x.CompteImmobilisation).HasMaxLength(20); e.Property(x => x.CompteAmortissement).HasMaxLength(20); e.Property(x => x.CompteDotation).HasMaxLength(20);
            e.Property(x => x.CompteDepreciation).HasMaxLength(20); e.HasOne<FamilleEquipement>().WithMany().HasForeignKey(x => x.FamilleEquipementId); });
        m.Entity<Immobilisation>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Statut, x.CategorieId }); e.HasIndex(x => x.DepotId); e.HasIndex(x => x.ServiceId);
            e.HasIndex(x => x.EquipementId).IsUnique(); e.HasIndex(x => x.ParentId); e.HasIndex(x => x.FactureAchatId);
            e.Property(x => x.Code).HasMaxLength(40); e.Property(x => x.Designation).HasMaxLength(200); e.Property(x => x.NumeroSerie).HasMaxLength(100);
            e.HasOne(x => x.Categorie).WithMany().HasForeignKey(x => x.CategorieId);
            e.HasOne<Immobilisation>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Fournisseur).WithMany().HasForeignKey(x => x.FournisseurId);
            e.HasOne<Tier>().WithMany().HasForeignKey(x => x.AcheteurId);
            e.HasOne<FactureAchat>().WithMany().HasForeignKey(x => x.FactureAchatId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne<ServiceRh>().WithMany().HasForeignKey(x => x.ServiceId);
            e.HasOne<Employe>().WithMany().HasForeignKey(x => x.ResponsableId);
            e.HasOne<Equipement>().WithMany().HasForeignKey(x => x.EquipementId);
            e.HasMany(x => x.Couts).WithOne().HasForeignKey(x => x.ImmobilisationId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<ElementCoutImmobilisation>(e => { e.HasIndex(x => x.LigneFactureAchatId); e.HasIndex(x => x.OrdreTravailId); e.Property(x => x.Libelle).HasMaxLength(250);
            e.HasOne<LigneFactureAchat>().WithMany().HasForeignKey(x => x.LigneFactureAchatId); e.HasOne<OrdreTravail>().WithMany().HasForeignKey(x => x.OrdreTravailId); });
        m.Entity<EvenementImmobilisation>(e => { e.HasIndex(x => new { x.ImmobilisationId, x.Date }); e.Property(x => x.Libelle).HasMaxLength(500);
            e.HasOne<Immobilisation>().WithMany().HasForeignKey(x => x.ImmobilisationId); });
        m.Entity<LotDotations>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => x.Au); });
        m.Entity<DotationImmobilisation>(e => { e.HasIndex(x => new { x.ImmobilisationId, x.Au }); e.HasIndex(x => x.LotDotationsId);
            e.HasOne<Immobilisation>().WithMany().HasForeignKey(x => x.ImmobilisationId); e.HasOne<LotDotations>().WithMany().HasForeignKey(x => x.LotDotationsId); });
        m.Entity<InventaireImmobilisations>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.InventaireImmobilisationsId); });
        m.Entity<LigneInventaireImmobilisation>(e => { e.HasIndex(x => new { x.InventaireImmobilisationsId, x.ImmobilisationId }).IsUnique();
            e.HasOne(x => x.Immobilisation).WithMany().HasForeignKey(x => x.ImmobilisationId); });
        m.Entity<ConnexionEquipement>(e =>
        {
            e.HasIndex(x => x.EquipementId); e.HasIndex(x => x.Jeton).IsUnique(); e.HasIndex(x => new { x.Actif, x.Protocole });
            e.Property(x => x.Libelle).HasMaxLength(120); e.Property(x => x.Hote).HasMaxLength(255); e.Property(x => x.Url).HasMaxLength(1000);
            e.Property(x => x.Sujet).HasMaxLength(500); e.Property(x => x.Jeton).HasMaxLength(64); e.Property(x => x.DerniereErreur).HasMaxLength(1000);
            e.HasMany(x => x.Regles).WithOne().HasForeignKey(x => x.ConnexionEquipementId);
        });
        m.Entity<RegleAlarme>(e =>
        {
            e.Property(x => x.Libelle).HasMaxLength(200); e.Property(x => x.Variable).HasMaxLength(200); e.Property(x => x.Valeur).HasMaxLength(500);
            e.HasOne<CodeDefaillance>().WithMany().HasForeignKey(x => x.ModeDefaillanceId);
        });
        m.Entity<EvenementEquipement>(e =>
        {
            e.HasIndex(x => new { x.EquipementId, x.Cle, x.Active }); e.HasIndex(x => x.Date); e.HasIndex(x => new { x.Active, x.Niveau });
            e.Property(x => x.Cle).HasMaxLength(250); e.Property(x => x.Code).HasMaxLength(100); e.Property(x => x.Message).HasMaxLength(2000); e.Property(x => x.Valeur).HasMaxLength(500);
            e.HasOne<Equipement>().WithMany().HasForeignKey(x => x.EquipementId);
            e.HasOne<ConnexionEquipement>().WithMany().HasForeignKey(x => x.ConnexionEquipementId);
            e.HasOne<DemandeIntervention>().WithMany().HasForeignKey(x => x.DemandeInterventionId);
        });
        m.Entity<MouvementStock>().HasIndex(x => x.OrdreTravailId);
        m.Entity<MouvementStock>().HasIndex(x => x.ImmobilisationId);
        m.Entity<MouvementStock>().HasOne<OrdreTravail>().WithMany().HasForeignKey(x => x.OrdreTravailId);

        m.Entity<Chantier>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.DepotId, x.Statut });
            e.HasOne<Tier>().WithMany().HasForeignKey(x => x.ClientId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<LotChantier>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Code }).IsUnique();
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<TacheChantier>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.DateDebut });
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<JournalChantier>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Date });
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<DepenseChantier>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Statut });
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId);
            e.HasOne<Tier>().WithMany().HasForeignKey(x => x.FournisseurId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<ConsommationChantier>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => new { x.ChantierId, x.Statut });
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.ConsommationId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<LigneConsommationChantier>(e =>
        {
            e.HasOne<Article>().WithMany().HasForeignKey(x => x.ArticleId);
            e.HasOne<Lot>().WithMany().HasForeignKey(x => x.LotStockId);
            e.HasOne<Zone>().WithMany().HasForeignKey(x => x.ZoneId);
        });
        m.Entity<MouvementStock>().HasOne<ConsommationChantier>().WithMany().HasForeignKey(x => x.ConsommationChantierId);
        m.Entity<PosteMarche>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique();
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AvenantChantier>().WithMany().HasForeignKey(x => x.AvenantId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<AvenantChantier>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique();
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<SituationTravaux>(e =>
        {
            e.HasIndex(x => new { x.ChantierId, x.Numero }).IsUnique();
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.SituationId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<LigneSituation>(e =>
        {
            e.HasIndex(x => new { x.SituationId, x.PosteId }).IsUnique();
            e.HasOne<PosteMarche>().WithMany().HasForeignKey(x => x.PosteId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<ReserveChantier>(e =>
        {
            e.HasIndex(x => x.ChantierId);
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<LotChantier>().WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<CautionChantier>(e =>
        {
            e.HasIndex(x => x.ChantierId);
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<PieceChantier>(e =>
        {
            e.HasIndex(x => x.DocumentId).IsUnique(); e.HasIndex(x => x.FactureAchatId).IsUnique(); e.HasIndex(x => x.BonCommandeId).IsUnique();
            e.HasOne<Chantier>().WithMany().HasForeignKey(x => x.ChantierId);
            e.HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId);
            e.HasOne<FactureAchat>().WithMany().HasForeignKey(x => x.FactureAchatId);
            e.HasOne<BonCommande>().WithMany().HasForeignKey(x => x.BonCommandeId);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        m.Entity<Sequence>().HasIndex(x => x.Code).IsUnique();
        m.Entity<TauxTva>().HasIndex(x => x.Code).IsUnique();
        m.Entity<ModePaiement>().HasIndex(x => x.Code).IsUnique();
        m.Entity<TauxRetenue>().HasIndex(x => x.Code).IsUnique();
        m.Entity<FormeJuridique>().HasIndex(x => x.Code).IsUnique();
        m.Entity<RegimeFiscal>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Banque>().HasIndex(x => x.Code).IsUnique();
        m.Entity<ConditionPaiement>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Unite>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Famille>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Utilisateur>().HasIndex(x => x.Login).IsUnique();
        m.Entity<Utilisateur>().HasOne(x => x.Profil).WithMany().HasForeignKey(x => x.ProfilId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<Utilisateur>().HasMany(x => x.ProfilsSupplementaires).WithOne().HasForeignKey(x => x.UtilisateurId).OnDelete(DeleteBehavior.Cascade);
        m.Entity<UtilisateurProfil>().HasOne(x => x.Profil).WithMany().HasForeignKey(x => x.ProfilId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<UtilisateurProfil>().HasIndex(x => new { x.UtilisateurId, x.ProfilId }).IsUnique();
        m.Entity<Profil>().HasIndex(x => x.Nom).IsUnique();
        m.Entity<Profil>().HasMany(x => x.Droits).WithOne().HasForeignKey(x => x.ProfilId);
        m.Entity<ProfilDroit>().HasIndex(x => new { x.ProfilId, x.Module }).IsUnique();
        m.Entity<Article>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.CodeBarre);
            e.HasIndex(x => x.ModeleId);
            e.HasOne(x => x.Modele).WithMany().HasForeignKey(x => x.ModeleId);
            e.HasOne(x => x.FournisseurPrincipal).WithMany().HasForeignKey(x => x.FournisseurPrincipalId);
            e.HasMany(x => x.Attributs).WithOne().HasForeignKey(x => x.ArticleId);
            e.HasMany(x => x.ValeursVariante).WithOne().HasForeignKey(x => x.ArticleId);
        });
        m.Entity<Famille>().HasOne<Famille>().WithMany().HasForeignKey(x => x.ParentId);
        m.Entity<Attribut>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasMany(x => x.Valeurs).WithOne().HasForeignKey(x => x.AttributId);
        });
        m.Entity<DemandeTransfert>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasOne(x => x.DepotDemandeur).WithMany().HasForeignKey(x => x.DepotDemandeurId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DepotSource).WithMany().HasForeignKey(x => x.DepotSourceId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.DemandeId);
        });
        m.Entity<ArticleFournisseur>(e =>
        {
            e.HasIndex(x => new { x.ArticleId, x.FournisseurId }).IsUnique();
            e.HasOne<Article>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<BordereauRemise>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.BordereauId);
        });
        m.Entity<LigneBordereau>().HasIndex(x => x.ReglementId);
        m.Entity<LigneBordereau>().HasIndex(x => x.TraiteId);
        m.Entity<LigneBordereau>().HasIndex(x => x.PaiementTicketId);
        m.Entity<SessionPos>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.UtilisateurId, x.Statut });
            e.HasMany(x => x.Modes).WithOne().HasForeignKey(x => x.SessionId);
        });
        m.Entity<TicketPos>(e =>
        {
            e.HasIndex(x => x.SessionPosId);
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => x.Date);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.TicketId);
            e.HasMany(x => x.Paiements).WithOne().HasForeignKey(x => x.TicketId);
        });
        m.Entity<LigneTicket>().HasOne<Article>().WithMany().HasForeignKey(x => x.ArticleId);
        m.Entity<TableRestauration>(e =>
        {
            e.HasIndex(x => new { x.DepotId, x.Code }).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Code).HasMaxLength(40); e.Property(x => x.Libelle).HasMaxLength(120); e.Property(x => x.Salle).HasMaxLength(100);
        });
        m.Entity<CarteRestauration>(e =>
        {
            e.HasIndex(x => new { x.DepotId, x.ArticleId }).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Article).WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Nomenclature>().WithMany().HasForeignKey(x => x.NomenclatureId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Categorie).HasMaxLength(100); e.Property(x => x.Allergenes).HasMaxLength(1000);
        });
        m.Entity<CommandeRestauration>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.DepotId, x.Statut });
            e.HasIndex(x => x.DateEvenement);
            e.HasIndex(x => x.TableId).IsUnique().HasDatabaseName("UX_Restauration_TableOccupee")
                .HasFilter("\"TableId\" IS NOT NULL AND \"Statut\" IN (0, 1, 2, 3, 4)");
            e.HasIndex(x => x.TicketPosId).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.DateEvenement).HasColumnType("timestamp without time zone");
            e.HasOne(x => x.Table).WithMany().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TicketPos).WithMany().HasForeignKey(x => x.TicketPosId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Tier>().WithMany().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.CommandeId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<LigneCommandeRestauration>(e =>
        {
            e.HasOne<CarteRestauration>().WithMany().HasForeignKey(x => x.CarteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Article>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Nomenclature>().WithMany().HasForeignKey(x => x.NomenclatureId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<MouvementCaisse>().HasIndex(x => x.TicketPosId);
        m.Entity<ModificationTicket>().HasIndex(x => x.TicketId);
        m.Entity<PosteTravail>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Nomenclature>(e => { e.HasIndex(x => x.ArticleId); e.HasMany(x => x.Composants).WithOne().HasForeignKey(x => x.NomenclatureId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Operations).WithOne().HasForeignKey(x => x.NomenclatureId).OnDelete(DeleteBehavior.Cascade); });
        m.Entity<OrdreFabrication>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.Statut, x.DatePrevue });
            e.HasOne(x => x.Nomenclature).WithMany().HasForeignKey(x => x.NomenclatureId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Composants).WithOne().HasForeignKey(x => x.OrdreFabricationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Operations).WithOne().HasForeignKey(x => x.OrdreFabricationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Temps).WithOne().HasForeignKey(x => x.OrdreFabricationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Frais).WithOne().HasForeignKey(x => x.OrdreFabricationId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<MouvementStock>().HasIndex(x => x.OrdreFabricationId);
        m.Entity<ServiceRh>().HasIndex(x => x.Code).IsUnique();
        m.Entity<FonctionRh>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Employe>(e =>
        {
            e.HasIndex(x => x.Matricule).IsUnique();
            e.HasIndex(x => x.CodePointeuse);
            e.HasIndex(x => x.Cin);
            e.HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Fonction).WithMany().HasForeignKey(x => x.FonctionId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<AyantDroit>().HasIndex(x => x.EmployeId);
        m.Entity<ContratTravail>(e => { e.HasIndex(x => x.Numero).IsUnique(); e.HasIndex(x => x.EmployeId);
            e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Cascade); });
        m.Entity<HoraireTravail>().HasIndex(x => x.Code).IsUnique();
        m.Entity<PlanningType>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasMany(x => x.Jours).WithOne().HasForeignKey(x => x.PlanningTypeId).OnDelete(DeleteBehavior.Cascade); });
        m.Entity<AffectationPlanning>().HasIndex(x => new { x.EmployeId, x.Date }).IsUnique();
        m.Entity<JourFerie>().HasIndex(x => x.Date).IsUnique();
        m.Entity<CommandePointeuse>().HasIndex(x => new { x.PointeuseId, x.AcquitteeLe });
        // Heures de pointage et de présence en heure locale de l'entreprise (« mur »), sans fuseau
        const string local = "timestamp without time zone";
        m.Entity<Pointage>().Property(x => x.DateHeure).HasColumnType(local);
        m.Entity<Pointeuse>().Property(x => x.DernierPointageRecu).HasColumnType(local);
        m.Entity<PresenceJour>(e =>
        {
            e.Property(x => x.DebutPrevu).HasColumnType(local); e.Property(x => x.FinPrevue).HasColumnType(local);
            e.Property(x => x.Entree).HasColumnType(local); e.Property(x => x.Sortie).HasColumnType(local);
        });
        m.Entity<Pointage>(e => { e.HasIndex(x => new { x.EmployeId, x.DateHeure }); e.HasIndex(x => new { x.Code, x.DateHeure }); e.HasIndex(x => x.PointeuseId); });
        m.Entity<TypeAbsence>().HasIndex(x => x.Code).IsUnique();
        m.Entity<DemandeAbsence>(e => { e.HasIndex(x => new { x.EmployeId, x.Du }); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TypeAbsence).WithMany().HasForeignKey(x => x.TypeAbsenceId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<PresenceJour>(e => { e.HasIndex(x => new { x.EmployeId, x.Date }).IsUnique(); e.HasIndex(x => new { x.Date, x.ServiceId }); });
        m.Entity<ClotureMoisPresence>().HasIndex(x => new { x.Annee, x.Mois, x.ServiceId });
        m.Entity<RubriquePaie>().HasIndex(x => x.Code).IsUnique();
        m.Entity<ElementFixePaie>(e => { e.HasIndex(x => x.EmployeId); e.HasOne(x => x.Rubrique).WithMany().HasForeignKey(x => x.RubriqueId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<ElementVariablePaie>(e => { e.HasIndex(x => new { x.Annee, x.Mois, x.EmployeId }); e.HasOne(x => x.Rubrique).WithMany().HasForeignKey(x => x.RubriqueId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<PretSalarie>(e => { e.HasIndex(x => x.EmployeId); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<PeriodePaie>().HasIndex(x => new { x.Annee, x.Mois }).IsUnique();
        m.Entity<HistoriqueSalaire>().HasIndex(x => new { x.EmployeId, x.DateEffet }).IsUnique();
        m.Entity<BulletinPaie>(e =>
        {
            e.HasIndex(x => new { x.Annee, x.Mois, x.EmployeId }).IsUnique();
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.BulletinPaieId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<LigneBulletin>().HasIndex(x => x.PretSalarieId);
        m.Entity<LigneBulletin>().HasIndex(x => x.CessionSalaireId);
        m.Entity<LigneBulletin>().HasIndex(x => x.SanctionDisciplinaireId);
        m.Entity<RemboursementPret>().HasIndex(x => x.PretSalarieId);
        m.Entity<CessionSalaire>(e => { e.HasIndex(x => x.EmployeId); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<HeuresSupSaisie>(e => { e.HasIndex(x => new { x.EmployeId, x.Date }); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<DemandeEmploye>(e => { e.HasIndex(x => new { x.EmployeId, x.Statut }); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<SanctionDisciplinaire>(e => { e.HasIndex(x => x.EmployeId); e.HasOne(x => x.Employe).WithMany().HasForeignKey(x => x.EmployeId).OnDelete(DeleteBehavior.Restrict); });
        m.Entity<MouvementBanque>(e =>
        {
            e.HasIndex(x => new { x.CompteBanqueId, x.Date });
            e.HasIndex(x => x.TransfertId);
            e.HasIndex(x => x.BordereauId);
            e.HasIndex(x => x.PaiementFournisseurId);
            e.HasIndex(x => x.ReglementId);
        });
        m.Entity<Caisse>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasMany(x => x.Utilisateurs).WithOne().HasForeignKey(x => x.CaisseId);
            e.HasOne(x => x.Responsable).WithMany().HasForeignKey(x => x.ResponsableId);
        });
        m.Entity<CaisseUtilisateur>().HasIndex(x => new { x.CaisseId, x.UtilisateurId }).IsUnique();
        m.Entity<CaisseUtilisateur>().HasOne<Utilisateur>().WithMany().HasForeignKey(x => x.UtilisateurId);
        m.Entity<CompteBanque>().HasIndex(x => x.Code).IsUnique();
        m.Entity<MouvementCaisse>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.CaisseId, x.Date });
            e.HasIndex(x => x.ReglementId);
            e.HasIndex(x => x.PaiementFournisseurId);
            e.HasIndex(x => x.TransfertId);
            e.HasOne<CategorieCharge>().WithMany().HasForeignKey(x => x.CategorieChargeId);
            e.HasOne<TransfertTresorerie>().WithMany().HasForeignKey(x => x.TransfertId);
            e.HasOne<ClotureCaisse>().WithMany().HasForeignKey(x => x.ClotureId);
        });
        m.Entity<TransfertTresorerie>().HasIndex(x => x.Numero).IsUnique();
        m.Entity<Depot>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasMany(x => x.Zones).WithOne().HasForeignKey(x => x.DepotId);
        });
        m.Entity<Utilisateur>().HasMany(x => x.Depots).WithOne().HasForeignKey(x => x.UtilisateurId);
        m.Entity<ArticleDepot>().HasIndex(x => new { x.ArticleId, x.DepotId }).IsUnique();
        m.Entity<Lot>().HasIndex(x => new { x.ArticleId, x.Numero }).IsUnique();
        m.Entity<NumeroSerie>().HasIndex(x => new { x.ArticleId, x.Numero }).IsUnique();
        m.Entity<StockLigne>().HasIndex(x => new { x.ArticleId, x.DepotId, x.ZoneId, x.LotId });
        m.Entity<MouvementStock>(e =>
        {
            e.HasIndex(x => new { x.ArticleId, x.Date });
            e.HasIndex(x => new { x.DepotId, x.Date });
        });
        m.Entity<MotifAjustement>().HasIndex(x => x.Code).IsUnique();
        m.Entity<Inventaire>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.InventaireId);
        });
        m.Entity<BonCommande>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.BonCommandeId);
        });
        m.Entity<CategorieCharge>().HasIndex(x => x.Code).IsUnique();
        m.Entity<LigneFactureAchat>().HasOne(x => x.CategorieCharge).WithMany().HasForeignKey(x => x.CategorieChargeId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<FactureAchat>().HasMany(x => x.Echeances).WithOne().HasForeignKey(x => x.FactureAchatId);
        m.Entity<ModeleCharge>(e =>
        {
            e.HasOne(x => x.Fournisseur).WithMany().HasForeignKey(x => x.FournisseurId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.ModeleChargeId);
        });
        m.Entity<PieceJointe>().HasIndex(x => new { x.Entite, x.EntiteId });
        m.Entity<FactureAchat>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.FournisseurId, x.NumeroFournisseur });
            e.HasOne(x => x.FactureOrigine).WithMany().HasForeignKey(x => x.FactureOrigineId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.FactureAchatId);
        });
        m.Entity<PaiementFournisseur>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Imputations).WithOne().HasForeignKey(x => x.PaiementId);
        });
        m.Entity<ImputationAchat>(e =>
        {
            e.HasOne(x => x.Facture).WithMany().HasForeignKey(x => x.FactureId);
            e.HasOne(x => x.Avoir).WithMany().HasForeignKey(x => x.AvoirId);
        });
        m.Entity<CertificatRetenue>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.CertificatRetenueId);
        });
        m.Entity<ContratLocation>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasOne(x => x.Tier).WithMany().HasForeignKey(x => x.TierId);
            e.HasOne(x => x.Depot).WithMany().HasForeignKey(x => x.DepotId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.ContratLocationId);
        });
        m.Entity<CategorieContrat>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasOne<ModeleContrat>().WithMany().HasForeignKey(x => x.ModeleId).OnDelete(DeleteBehavior.SetNull); });
        m.Entity<ClauseContrat>(e => e.HasIndex(x => x.Code).IsUnique());
        m.Entity<ModeleContrat>(e => e.HasIndex(x => x.Code).IsUnique());
        m.Entity<ContratCommercial>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => new { x.Statut, x.DateFin });
            e.HasOne(x => x.Tier).WithMany().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Categorie).WithMany().HasForeignKey(x => x.CategorieId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ContratCommercial>().WithMany().HasForeignKey(x => x.ContratParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Articles).WithOne().HasForeignKey(x => x.ContratId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<VersionContrat>(e => { e.HasIndex(x => x.ContratId); e.HasOne<ContratCommercial>().WithMany().HasForeignKey(x => x.ContratId).OnDelete(DeleteBehavior.Cascade); });
        m.Entity<EcheanceContrat>(e => { e.HasIndex(x => new { x.Fait, x.Date }); e.HasOne<ContratCommercial>().WithMany().HasForeignKey(x => x.ContratId).OnDelete(DeleteBehavior.Cascade); });
        m.Entity<ModeleMessage>(e => { e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Objet, x.Canal, x.Langue }); });
        m.Entity<MessageCommunication>(e =>
        {
            e.HasIndex(x => x.CreeLe); e.HasIndex(x => new { x.TierId, x.Objet }); e.HasIndex(x => new { x.SourceType, x.SourceId }); e.HasIndex(x => x.Statut);
            e.HasOne(x => x.Tier).WithMany().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.PiecesJointes).WithOne().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<FactureLocation>(e =>
        {
            e.HasIndex(x => x.DocumentId);
            e.HasOne<ContratLocation>().WithMany().HasForeignKey(x => x.ContratLocationId);
        });
        m.Entity<BonStock>(e =>
        {
            e.HasIndex(x => new { x.Type, x.Numero }).IsUnique();
            e.HasOne(x => x.Depot).WithMany().HasForeignKey(x => x.DepotId);
            e.HasOne(x => x.DepotCible).WithMany().HasForeignKey(x => x.DepotCibleId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.BonStockId);
        });
        m.Entity<Reception>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.ReceptionId);
        });

        m.Entity<Tier>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.MatriculeFiscal);
            e.HasIndex(x => x.RaisonSociale);
            e.HasMany(x => x.Contacts).WithOne().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Comptes).WithOne().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<PrixTier>(e =>
        {
            e.HasOne(x => x.Tier).WithMany().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Article).WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<Document>(e =>
        {
            e.HasIndex(x => new { x.Type, x.Numero }).IsUnique();
            e.HasIndex(x => new { x.TierId, x.Statut });
            e.HasOne(x => x.DocumentOrigine).WithMany().HasForeignKey(x => x.DocumentOrigineId);
            e.HasMany(x => x.Lignes).WithOne().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<Reglement>(e =>
        {
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasMany(x => x.Imputations).WithOne().HasForeignKey(x => x.ReglementId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.CompteBanque).WithMany().HasForeignKey(x => x.CompteBanqueId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<Imputation>(e =>
        {
            e.HasOne(x => x.Facture).WithMany().HasForeignKey(x => x.FactureId);
            e.HasOne(x => x.Avoir).WithMany().HasForeignKey(x => x.AvoirId);
        });
        m.Entity<Traite>().HasIndex(x => x.Numero).IsUnique();
        m.Entity<FactureElectronique>().HasIndex(x => x.DocumentId).IsUnique();
        m.Entity<JournalEfacture>().HasIndex(x => x.DocumentId);

        // Aucune suppression en cascade hors compositions : un élément utilisé ne peut pas être supprimé.
        var compositions = new[]
        {
            typeof(LigneDocument), typeof(Contact), typeof(CompteBancaire), typeof(PrixTier), typeof(AttributValeur),
            typeof(ArticleAttribut), typeof(ArticleVarianteValeur), typeof(UtilisateurDepot), typeof(ArticleDepot),
            typeof(InventaireLigne), typeof(LigneBonCommande), typeof(LigneReception), typeof(LigneFactureAchat), typeof(LigneCertificat), typeof(LigneBonStock), typeof(LigneContratLocation), typeof(ProfilDroit), typeof(EcheanceAchat), typeof(LigneModeleCharge), typeof(CaisseUtilisateur), typeof(LigneTicket), typeof(PaiementTicket), typeof(LigneBordereau), typeof(LigneDemandeTransfert), typeof(SessionPosMode)
        };
        foreach (var fk in m.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            var cascade = compositions.Contains(fk.DeclaringEntityType.ClrType)
                || (fk.DeclaringEntityType.ClrType == typeof(LigneCommandeRestauration) && fk.PrincipalEntityType.ClrType == typeof(CommandeRestauration))
                || (fk.DeclaringEntityType.ClrType == typeof(LigneConsommationChantier) && fk.PrincipalEntityType.ClrType == typeof(ConsommationChantier))
                || (fk.PrincipalEntityType.ClrType == typeof(PlanMaintenance) && (fk.DeclaringEntityType.ClrType == typeof(TachePlanMaintenance) || fk.DeclaringEntityType.ClrType == typeof(PiecePlanMaintenance)))
                || (fk.PrincipalEntityType.ClrType == typeof(OrdreTravail) && (fk.DeclaringEntityType.ClrType == typeof(TacheOrdreTravail)
                    || fk.DeclaringEntityType.ClrType == typeof(MainOeuvreOrdreTravail) || fk.DeclaringEntityType.ClrType == typeof(CoutExterneOrdreTravail)))
                || (fk.PrincipalEntityType.ClrType == typeof(Equipement) && fk.DeclaringEntityType.ClrType == typeof(PieceRechangeEquipement))
                || (fk.PrincipalEntityType.ClrType == typeof(Immobilisation) && fk.DeclaringEntityType.ClrType == typeof(ElementCoutImmobilisation))
                || (fk.PrincipalEntityType.ClrType == typeof(InventaireImmobilisations) && fk.DeclaringEntityType.ClrType == typeof(LigneInventaireImmobilisation))
                || (fk.PrincipalEntityType.ClrType == typeof(ConnexionEquipement) && fk.DeclaringEntityType.ClrType == typeof(RegleAlarme))
                || (fk.DeclaringEntityType.ClrType == typeof(LigneCleAnalytique) && fk.PrincipalEntityType.ClrType == typeof(CleAnalytique))
                || (fk.DeclaringEntityType.ClrType == typeof(LignePieceAnalytique) && fk.PrincipalEntityType.ClrType == typeof(PieceAnalytique))
                || (fk.DeclaringEntityType.ClrType == typeof(Imputation) && fk.PrincipalEntityType.ClrType == typeof(Reglement))
                || (fk.DeclaringEntityType.ClrType == typeof(ImputationAchat) && fk.PrincipalEntityType.ClrType == typeof(PaiementFournisseur))
                || (fk.DeclaringEntityType.ClrType == typeof(UtilisateurProfil) && fk.PrincipalEntityType.ClrType == typeof(Utilisateur));
            fk.DeleteBehavior = cascade ? DeleteBehavior.Cascade : DeleteBehavior.Restrict;
        }

        // Coûts unitaires (CMUP, coût de lot, de série, de mouvement, de ligne) : 6 décimales, pour que les moyennes pondérées
        // successives ne dérivent pas d'un millime (75,000 et non 75,001). Les montants restent arrondis au millime.
        foreach (var p in m.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
                     .Where(p => (p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)) && Montant.ProprietesCout.Contains(p.Name)))
        { p.SetPrecision(18); p.SetScale(Montant.DecimalesCout); }
    }
}
