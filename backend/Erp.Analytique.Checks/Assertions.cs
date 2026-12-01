using System.Net;
using System.Text.Json;
using Erp.Restauration.Checks;
using Npgsql;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class Assertions
{
    public static int Id(JsonElement element) => element.GetProperty("id").GetInt32();
    public static int Version(JsonElement element) => element.GetProperty("version").GetInt32();
    public static void Status(HttpStatusCode expected, ApiResponse response) => Equal(expected, response.Status, response.Raw);
    public static decimal Amount(JsonElement element, string property = "montant") => element.GetProperty(property).GetDecimal();
    public static JsonElement[] Items(JsonElement element) => element.GetProperty("items").EnumerateArray().ToArray();

    /// <summary>Release a real PostgreSQL row lock only after both HTTP transactions are waiting.
    /// The second analytical writer can wait on the module advisory lock held by the first writer.</summary>
    public static async Task<ApiResponse[]> ConcurrentBlocked(LocalApi api, string table, int id,
        Func<Task<ApiResponse>> request, Func<Task<ApiResponse>>? secondRequest = null)
    {
        if (table is not ("PeriodesAnalytiques" or "PiecesAnalytiques" or "FacturesAchat" or "Chantiers"))
            throw new ArgumentException("Unexpected concurrency barrier table.", nameof(table));
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand($"SELECT \"Id\" FROM \"{table}\" WHERE \"Id\" = @id FOR UPDATE", connection, transaction))
        {
            command.Parameters.AddWithValue("id", id);
            True(await command.ExecuteScalarAsync() != null, "Concurrency barrier row does not exist.");
        }
        var first = request();
        var second = (secondRequest ?? request)();
        var blocked = 0L;
        try
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                await using var query = new NpgsqlCommand("SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND (query LIKE @table OR query LIKE '%pg_advisory_xact_lock%')", connection, transaction);
                query.Parameters.AddWithValue("table", "%\"" + table + "\"%FOR UPDATE%");
                blocked = (long)(await query.ExecuteScalarAsync())!;
                if (blocked >= 2) break;
                await using var clear = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", connection, transaction);
                await clear.ExecuteNonQueryAsync();
                await Task.Delay(50);
            }
        }
        finally { await transaction.CommitAsync(); }
        var responses = await Task.WhenAll(first, second);
        True(blocked >= 2, "Both HTTP requests were not observed concurrently waiting in the real PostgreSQL lock chain.");
        return responses;
    }
}
