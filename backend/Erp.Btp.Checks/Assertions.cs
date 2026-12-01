using System.Net;
using System.Text.Json;
using Erp.Restauration.Checks;
using Npgsql;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

internal static class Assertions
{
    public static int Id(JsonElement element) => element.GetProperty("id").GetInt32();
    public static int Version(JsonElement element) => element.GetProperty("version").GetInt32();
    public static void Status(HttpStatusCode expected, ApiResponse response) => Equal(expected, response.Status, response.Raw);

    /// <summary>Inspect the complete JSON tree, not merely top-level properties.</summary>
    public static void NoFinancialFields(JsonElement element, string path = "$")
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                var key = property.Name.ToLowerInvariant();
                True(!new[] { "prix", "cout", "coût", "montant", "marge", "budget", "contratht", "totalht", "totalttc", "totaltva", "facture" }.Any(key.Contains),
                    $"Terrain response exposes financial property {path}.{property.Name}");
                NoFinancialFields(property.Value, path + "." + property.Name);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var child in element.EnumerateArray()) NoFinancialFields(child, $"{path}[{index++}]");
        }
    }

    /// <summary>Hold an independent database row lock until both real HTTP requests wait for it.</summary>
    public static async Task<ApiResponse[]> ConcurrentBlocked(LocalApi api, string table, int id, Func<Task<ApiResponse>> request, Func<Task<ApiResponse>>? secondRequest = null)
    {
        // Names come from the test, never from a request, but still keep SQL identifiers allow-listed.
        if (table is not ("Chantiers" or "Articles"))
            throw new ArgumentException("Unexpected test table.", nameof(table));
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var locked = new NpgsqlCommand($"SELECT \"Id\" FROM \"{table}\" WHERE \"Id\" = @id FOR UPDATE", connection, transaction))
        {
            locked.Parameters.AddWithValue("id", id);
            True(await locked.ExecuteScalarAsync() != null, "The concurrency barrier row does not exist.");
        }
        var first = request();
        var second = (secondRequest ?? request)();
        var blocked = 0L;
        try
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                await using var inspect = new NpgsqlCommand("SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE @table", connection, transaction);
                inspect.Parameters.AddWithValue("table", "%\"" + table + "\"%FOR UPDATE%");
                blocked = (long)(await inspect.ExecuteScalarAsync())!;
                if (blocked >= 2) break;
                await using var clear = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", connection, transaction);
                await clear.ExecuteNonQueryAsync();
                await Task.Delay(50);
            }
        }
        finally { await transaction.CommitAsync(); }
        var responses = await Task.WhenAll(first, second);
        True(blocked >= 2, "Both HTTP requests were not observed concurrently blocked by the PostgreSQL row lock.");
        return responses;
    }
}
