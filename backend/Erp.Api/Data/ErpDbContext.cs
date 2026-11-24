using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Data;

public class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    public DbSet<Societe> Societes => Set<Societe>();
    public DbSet<Parametres> Parametres => Set<Parametres>();
    public DbSet<Sequence> Sequences => Set<Sequence>();
    public DbSet<TauxTva> TauxTva => Set<TauxTva>();
    public DbSet<ModePaiement> ModesPaiement => Set<ModePaiement>();
    public DbSet<TauxRetenue> TauxRetenue => Set<TauxRetenue>();
    public DbSet<RegleRemise> ReglesRemise => Set<RegleRemise>();
    public DbSet<FormeJuridique> FormesJuridiques => Set<FormeJuridique>();
    public DbSet<RegimeFiscal> RegimesFiscaux => Set<RegimeFiscal>();
    public DbSet<Banque> Banques => Set<Banque>();
    public DbSet<ConditionPaiement> ConditionsPaiement => Set<ConditionPaiement>();
    public DbSet<Unite> Unites => Set<Unite>();
    public DbSet<Famille> Familles => Set<Famille>();
    public DbSet<Utilisateur> Utilisateurs => Set<Utilisateur>();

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

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 3);
        b.Properties<decimal?>().HavePrecision(18, 3);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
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
        m.Entity<Article>().HasIndex(x => x.Code).IsUnique();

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
        });
        m.Entity<Imputation>(e =>
        {
            e.HasOne(x => x.Facture).WithMany().HasForeignKey(x => x.FactureId);
            e.HasOne(x => x.Avoir).WithMany().HasForeignKey(x => x.AvoirId);
        });
        m.Entity<Traite>().HasIndex(x => x.Numero).IsUnique();
        m.Entity<FactureElectronique>().HasIndex(x => x.DocumentId).IsUnique();

        // Aucune suppression en cascade hors compositions : un élément utilisé ne peut pas être supprimé.
        var compositions = new[] { typeof(LigneDocument), typeof(Contact), typeof(CompteBancaire), typeof(PrixTier) };
        foreach (var fk in m.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            var cascade = compositions.Contains(fk.DeclaringEntityType.ClrType)
                || (fk.DeclaringEntityType.ClrType == typeof(Imputation) && fk.PrincipalEntityType.ClrType == typeof(Reglement));
            fk.DeleteBehavior = cascade ? DeleteBehavior.Cascade : DeleteBehavior.Restrict;
        }
    }
}
