#pragma warning disable EF1001 // API EF « internes » publiques (différenciation de modèles), stables depuis EF Core 6
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Erp.Api.Data;

/// <summary>
/// Mise à jour du schéma au démarrage, sans perdre les données.
/// <list type="bullet">
/// <item>Base vide : création par les migrations (ou par le modèle s'il n'y a pas encore de migration).</item>
/// <item>Base existante créée avant les migrations (EnsureCreated) : « rattrapage » — ajout des tables, colonnes, index et clés
/// étrangères manquants d'après le modèle, puis enregistrement des migrations existantes comme déjà appliquées (ligne de base).</item>
/// <item>Base suivie par les migrations : application des migrations en attente (dotnet ef migrations add …).</item>
/// </list>
/// Le rattrapage n'ajoute que : il ne supprime ni ne renomme rien et ne change pas le type d'une colonne (ce sont les migrations qui le font).
/// </summary>
public static class MiseAJourBase
{
    const string Historique = "__EFMigrationsHistory";

    public static async Task Executer(ErpDbContext db, ILogger log)
    {
        var migrations = db.Database.GetMigrations().ToList();
        var tables = await Tables(db);
        var suivie = tables.Contains(Historique);
        tables.Remove(Historique);

        if (tables.Count == 0)
        {
            if (migrations.Count > 0) { log.LogInformation("Base vide : application des {N} migration(s).", migrations.Count); await db.Database.MigrateAsync(); }
            else { log.LogInformation("Base vide : création du schéma."); await db.Database.EnsureCreatedAsync(); }
            return;
        }

        if (suivie && migrations.Count > 0)
        {
            var enAttente = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (enAttente.Count > 0) log.LogInformation("Application des migrations : {M}", string.Join(", ", enAttente));
            await db.Database.MigrateAsync();
            return;
        }

        // Base existante non suivie (créée par EnsureCreated) ou pas encore de migration : rattrapage additif du schéma
        var n = await Rattraper(db, log);
        log.LogInformation(n == 0 ? "Schéma à jour." : "Schéma mis à jour : {N} opération(s) appliquée(s).", n);
        if (migrations.Count > 0)
        {
            // Ligne de base : le schéma correspond maintenant au modèle de la dernière migration
            var hist = db.GetService<IHistoryRepository>();
            var sql = hist.GetCreateIfNotExistsScript() + string.Concat(migrations.Select(m =>
                hist.GetInsertScript(new HistoryRow(m, ProductInfo.GetVersion()))));
            var cn = db.Database.GetDbConnection();
            await cn.OpenAsync();
            try { await using var tx = await cn.BeginTransactionAsync(); await Sql(cn, tx, sql); await tx.CommitAsync(); }
            finally { await cn.CloseAsync(); }
            log.LogInformation("Migrations enregistrées comme appliquées (ligne de base) : {M}", string.Join(", ", migrations));
        }
    }

    static async Task<HashSet<string>> Tables(ErpDbContext db) =>
        (await Requete(db, "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'"))
        .Select(r => r[0]).ToHashSet();

    static async Task<List<string[]>> Requete(ErpDbContext db, string sql)
    {
        var res = new List<string[]>();
        var cn = db.Database.GetDbConnection();
        var ouverte = cn.State == System.Data.ConnectionState.Open;
        if (!ouverte) await cn.OpenAsync();
        try
        {
            await using DbCommand cmd = cn.CreateCommand();
            cmd.CommandText = sql;
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var ligne = new string[r.FieldCount];
                for (var i = 0; i < r.FieldCount; i++) ligne[i] = r.IsDBNull(i) ? "" : r.GetValue(i).ToString()!;
                res.Add(ligne);
            }
        }
        finally { if (!ouverte) await cn.CloseAsync(); }
        return res;
    }

    /// <summary>Compare le modèle au schéma réel et crée ce qui manque. Renvoie le nombre d'opérations.</summary>
    public static async Task<int> Rattraper(ErpDbContext db, ILogger log)
    {
        var modele = db.GetService<IDesignTimeModel>().Model;
        var cible = modele.GetRelationalModel();
        // Toutes les opérations de création du modèle complet (différence avec un modèle vide)
        var operations = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, cible);

        var tables = await Tables(db);
        var colonnes = (await Requete(db, "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public'"))
            .Select(r => $"{r[0]}|{r[1]}").ToHashSet();
        var index = (await Requete(db, "SELECT indexname FROM pg_indexes WHERE schemaname = 'public'")).Select(r => r[0]).ToHashSet();
        // Échelle des colonnes numériques existantes : élargie si le modèle demande plus de décimales (jamais réduite)
        var echelles = (await Requete(db, "SELECT table_name, column_name, numeric_precision, numeric_scale FROM information_schema.columns WHERE table_schema = 'public' AND data_type = 'numeric'"))
            .ToDictionary(r => $"{r[0]}|{r[1]}", r => (Precision: int.TryParse(r[2], out var p) ? p : 0, Echelle: int.TryParse(r[3], out var e) ? e : 0));
        var contraintes = (await Requete(db, "SELECT constraint_name FROM information_schema.table_constraints WHERE table_schema = 'public'"))
            .Select(r => r[0]).ToHashSet();

        // Valeur par défaut d'une colonne ajoutée : celle d'une instance neuve de l'entité (initialiseurs C#), sinon une valeur neutre
        var parTable = modele.GetEntityTypes().Where(e => e.GetTableName() != null && !e.IsOwned()).GroupBy(e => e.GetTableName()!).ToDictionary(g => g.Key, g => g.First());
        object? ValeurDefaut(string table, AddColumnOperation c)
        {
            try
            {
                if (parTable.TryGetValue(table, out var et) && !et.ClrType.IsAbstract && et.ClrType.GetConstructor(Type.EmptyTypes) != null
                    && et.GetProperties().FirstOrDefault(p => p.GetColumnName() == c.Name) is { PropertyInfo: { } pi } prop)
                {
                    var v = pi.GetValue(Activator.CreateInstance(et.ClrType));
                    if (v != null)
                    {
                        if (prop.GetValueConverter() is { } conv) v = conv.ConvertToProvider(v);
                        else if (v is Enum) v = Convert.ToInt32(v);
                        return v;
                    }
                }
            }
            catch { /* valeur neutre */ }
            return ValeurNeutre(c.ClrType);
        }

        var aFaire = new List<MigrationOperation>();
        var differees = new List<MigrationOperation>();   // clés étrangères après toutes les tables
        foreach (var op in operations)
        {
            switch (op)
            {
                case CreateTableOperation t when !tables.Contains(t.Name):
                    // Table absente : créée sans ses clés étrangères (ajoutées ensuite, quand toutes les tables existent)
                    var fks = t.ForeignKeys.ToList();
                    t.ForeignKeys.Clear();
                    aFaire.Add(t);
                    differees.AddRange(fks.Select(fk => VersAjout(fk, t.Name)));
                    log.LogInformation("Rattrapage : table {T}", t.Name);
                    break;
                case CreateTableOperation t:
                    foreach (var c in t.Columns.Where(c => !colonnes.Contains($"{t.Name}|{c.Name}")))
                    {
                        c.Table = t.Name;
                        // Colonne obligatoire ajoutée à une table qui a déjà des lignes : valeur par défaut neutre
                        if (!c.IsNullable && c.DefaultValue == null && c.DefaultValueSql == null && c.ComputedColumnSql == null)
                            c.DefaultValue = ValeurDefaut(t.Name, c);
                        aFaire.Add(c);
                        log.LogInformation("Rattrapage : colonne {T}.{C}", t.Name, c.Name);
                    }
                    foreach (var c in t.Columns.Where(c => c.Scale is > 0 && echelles.TryGetValue($"{t.Name}|{c.Name}", out var ex) && ex.Echelle < c.Scale))
                    {
                        var ex = echelles[$"{t.Name}|{c.Name}"];
                        var precision = Math.Max(c.Precision ?? 18, ex.Precision - ex.Echelle + c.Scale!.Value);
                        aFaire.Add(new SqlOperation { Sql = $"ALTER TABLE \"{t.Name}\" ALTER COLUMN \"{c.Name}\" TYPE numeric({precision},{c.Scale})" });
                        log.LogInformation("Rattrapage : {T}.{C} en numeric({P},{S})", t.Name, c.Name, precision, c.Scale);
                    }
                    foreach (var u in t.UniqueConstraints.Where(u => !contraintes.Contains(u.Name) && !index.Contains(u.Name)))
                    {
                        u.Table = t.Name;
                        aFaire.Add(u);
                    }
                    differees.AddRange(t.ForeignKeys.Where(fk => !contraintes.Contains(fk.Name)).Select(fk => VersAjout(fk, t.Name)));
                    break;
                case CreateIndexOperation i when !index.Contains(i.Name):
                    differees.Add(i);
                    log.LogInformation("Rattrapage : index {I}", i.Name);
                    break;
                case CreateIndexOperation:
                    break;
                case CreateSequenceOperation s:
                    if (!(await Requete(db, $"SELECT 1 FROM pg_class WHERE relkind = 'S' AND relname = '{s.Name.Replace("'", "''")}'")).Any()) aFaire.Add(s);
                    break;
                case AlterDatabaseOperation or EnsureSchemaOperation:
                    break;   // extensions / schéma public : déjà en place
                default:
                    log.LogDebug("Rattrapage : opération ignorée {Op}", op.GetType().Name);
                    break;
            }
        }
        if (aFaire.Count == 0 && differees.Count == 0) return 0;

        var generateur = db.GetService<IMigrationsSqlGenerator>();
        var cn = db.Database.GetDbConnection();
        await cn.OpenAsync();
        try
        {
            await using var tx = await cn.BeginTransactionAsync();
            foreach (var c in generateur.Generate(aFaire, modele)) await Sql(cn, tx, c.CommandText);
            // Clés étrangères et index : chacun dans un point de sauvegarde, pour qu'une donnée incohérente n'empêche pas le reste
            var echecs = 0;
            foreach (var op in differees)
            {
                await Sql(cn, tx, "SAVEPOINT rattrapage");
                try
                {
                    foreach (var c in generateur.Generate(new[] { op }, modele)) await Sql(cn, tx, c.CommandText);
                    await Sql(cn, tx, "RELEASE SAVEPOINT rattrapage");
                }
                catch (DbException ex)
                {
                    echecs++;
                    await Sql(cn, tx, "ROLLBACK TO SAVEPOINT rattrapage");
                    log.LogWarning("Rattrapage : {Op} non appliquée ({Msg})", Nom(op), ex.Message);
                }
            }
            await tx.CommitAsync();
            return aFaire.Count + differees.Count - echecs;
        }
        finally { await cn.CloseAsync(); }
    }

    static async Task Sql(DbConnection cn, DbTransaction tx, string sql)
    {
        await using var cmd = cn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    static string Nom(MigrationOperation op) => op switch
    {
        AddForeignKeyOperation fk => $"clé étrangère {fk.Name}",
        CreateIndexOperation i => $"index {i.Name}",
        _ => op.GetType().Name
    };

    static AddForeignKeyOperation VersAjout(AddForeignKeyOperation fk, string table)
    {
        fk.Table = table;
        return fk;
    }

    static object? ValeurNeutre(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(string)) return "";
        if (t == typeof(byte[])) return Array.Empty<byte>();
        if (t == typeof(DateOnly)) return new DateOnly(2000, 1, 1);
        if (t == typeof(DateTime)) return new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        if (t == typeof(DateTimeOffset)) return new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        if (t.IsEnum) return Enum.GetValues(t).GetValue(0);
        return t.IsValueType ? Activator.CreateInstance(t) : null;
    }
}

/// <summary>Fabrique utilisée par « dotnet ef » (génération des migrations sans démarrer l'application ni joindre la base).</summary>
public class ErpDbContextFabrique : IDesignTimeDbContextFactory<ErpDbContext>
{
    public ErpDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Erp") ?? "Host=localhost;Database=erp;Username=erp;Password=erp";
        return new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(cs).ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning)).Options);
    }
}
