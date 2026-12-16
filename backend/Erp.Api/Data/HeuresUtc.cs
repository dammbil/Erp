using System.Collections.Concurrent;
using System.Data.Common;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Erp.Api.Data;

/// <summary>
/// Dates-heures envoyées à PostgreSQL pour une colonne « timestamp with time zone » : Npgsql n'accepte que l'UTC et
/// refuse une date locale (DateTime.Today, début de mois calculé, date saisie dans l'interface sans fuseau) par
/// « Cannot write DateTime with Kind=… to PostgreSQL type 'timestamp with time zone' », d'où une erreur interne.
/// Ces paramètres sont convertis en UTC juste avant l'exécution, en les lisant comme heure locale du serveur (celle
/// de l'entreprise) ; les colonnes « timestamp without time zone » (pointages, présence…) ne sont pas touchées.
/// </summary>
public sealed class HeuresUtc : DbCommandInterceptor
{
    public static readonly HeuresUtc Instance = new();
    static readonly ConcurrentDictionary<Type, (PropertyInfo? Type, PropertyInfo? Nom)> Proprietes = new();

    /// <summary>Paramètre destiné à une colonne avec fuseau (NpgsqlDbType.TimestampTz ou type de données « timestamptz »).</summary>
    static bool AvecFuseau(DbParameter p)
    {
        var (type, nom) = Proprietes.GetOrAdd(p.GetType(), t => (t.GetProperty("NpgsqlDbType"), t.GetProperty("DataTypeName")));
        var npg = type?.GetValue(p)?.ToString();
        if (npg == "TimestampTz") return true;
        if (npg is "Timestamp") return false;
        var n = nom?.GetValue(p) as string;
        if (n != null) return n is "timestamp with time zone" or "timestamptz";
        // Type non précisé : DbType.DateTime désigne « timestamptz » chez Npgsql (DateTime2 : sans fuseau)
        return npg == null && p.DbType == System.Data.DbType.DateTime;
    }

    public static void Corriger(DbCommand command)
    {
        foreach (DbParameter p in command.Parameters)
        {
            if (p.Value is DateTime d && d.Kind != DateTimeKind.Utc && AvecFuseau(p))
                p.Value = d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Local).ToUniversalTime();
        }
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    { Corriger(command); return result; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    { Corriger(command); return ValueTask.FromResult(result); }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    { Corriger(command); return result; }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<object> result, CancellationToken cancellationToken = default)
    { Corriger(command); return ValueTask.FromResult(result); }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    { Corriger(command); return result; }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    { Corriger(command); return ValueTask.FromResult(result); }
}
