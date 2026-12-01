using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Npgsql;

namespace Erp.Restauration.Checks;

/// <summary>Owns a child process; output is bounded and never contains test credentials.</summary>
public sealed class LocalProcess : IAsyncDisposable
{
    readonly Process process;
    readonly StringBuilder output = new();
    public string Output { get { lock (output) return output.ToString(); } }
    public bool HasExited => process.HasExited;
    public int ExitCode => process.ExitCode;

    public LocalProcess(string executable, IEnumerable<string> arguments, string workingDirectory, IDictionary<string, string>? environment = null)
    {
        var psi = new ProcessStartInfo(executable) { WorkingDirectory = workingDirectory, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in arguments) psi.ArgumentList.Add(arg);
        if (environment != null) foreach (var (key, value) in environment) psi.Environment[key] = value;
        process = new Process { StartInfo = psi };
        void Read(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            lock (output) { if (output.Length > 32_000) output.Remove(0, 16_000); output.AppendLine(e.Data); }
        }
        process.OutputDataReceived += Read; process.ErrorDataReceived += Read;
        process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
    }

    public async Task Wait(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        await process.WaitForExitAsync(cts.Token);
        if (process.ExitCode != 0) throw new InvalidOperationException($"{Path.GetFileName(process.StartInfo.FileName)} exited {process.ExitCode}: {Output}");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await process.WaitForExitAsync(cts.Token);
            }
        }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    public static int FreeLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop(); return port;
    }
}

/// <summary>Creates only a fresh owned cluster. It never accepts a user/database connection string.</summary>
public sealed class EphemeralPostgres : IAsyncDisposable
{
    readonly string binaryDirectory;
    LocalProcess? server;
    public string DirectoryPath { get; }
    public int Port { get; } = LocalProcess.FreeLoopbackPort();
    public string ConnectionString => new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = Port, Username = "erp_checks", Database = "restauration_checks", Pooling = false, SslMode = SslMode.Disable, Timeout = 3, CommandTimeout = 30 }.ToString();

    EphemeralPostgres(string binaryDirectory)
    {
        this.binaryDirectory = Path.GetFullPath(binaryDirectory);
        DirectoryPath = Directory.CreateTempSubdirectory("erp-restauration-checks-").FullName;
        File.WriteAllText(Path.Combine(DirectoryPath, "owned-by-restauration-checks"), "ephemeral test data only");
    }

    public static async Task<EphemeralPostgres> Start(string binaryDirectory)
    {
        var pg = new EphemeralPostgres(binaryDirectory);
        try
        {
            foreach (var name in new[] { "postgres", "initdb", "pg_ctl" })
                if (!File.Exists(Path.Combine(pg.binaryDirectory, name))) throw new FileNotFoundException($"Missing PostgreSQL executable: {name}");
            var data = Path.Combine(pg.DirectoryPath, "data");
            await using (var init = new LocalProcess(Path.Combine(pg.binaryDirectory, "initdb"), ["-D", data, "--username=erp_checks", "--auth=trust", "--encoding=UTF8", "--no-locale", "--no-sync"], pg.DirectoryPath))
                await init.Wait(TimeSpan.FromSeconds(45));
            // TCP loopback is sufficient; no Unix socket or externally reachable listener is needed.
            pg.server = new LocalProcess(Path.Combine(pg.binaryDirectory, "postgres"), ["-D", data, "-h", "127.0.0.1", "-p", pg.Port.ToString(), "-k", "", "-c", "fsync=off", "-c", "log_min_messages=warning"], pg.DirectoryPath);
            var adminCs = new NpgsqlConnectionStringBuilder(pg.ConnectionString) { Database = "postgres" }.ToString();
            var ready = false;
            for (var i = 0; i < 100; i++)
            {
                if (pg.server.HasExited) throw new InvalidOperationException("Local PostgreSQL exited: " + pg.server.Output);
                try
                {
                    await using var connection = new NpgsqlConnection(adminCs);
                    await connection.OpenAsync();
                    await using var create = new NpgsqlCommand("CREATE DATABASE restauration_checks", connection);
                    await create.ExecuteNonQueryAsync(); ready = true; break;
                }
                catch (NpgsqlException) { await Task.Delay(100); }
            }
            if (!ready) throw new InvalidOperationException("Local PostgreSQL did not become ready.");
            return pg;
        }
        catch { await pg.DisposeAsync(); throw; }
    }

    public async Task LoadBaseline(string sqlFile)
    {
        var sql = await File.ReadAllTextAsync(sqlFile);
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 90 };
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (server is { HasExited: false })
            {
                await using var stop = new LocalProcess(Path.Combine(binaryDirectory, "pg_ctl"), ["-D", Path.Combine(DirectoryPath, "data"), "-m", "fast", "-w", "stop"], DirectoryPath);
                try { await stop.Wait(TimeSpan.FromSeconds(15)); } catch { /* kill owned process below */ }
            }
        }
        finally
        {
            if (server != null) await server.DisposeAsync();
            if (File.Exists(Path.Combine(DirectoryPath, "owned-by-restauration-checks"))) Directory.Delete(DirectoryPath, recursive: true);
        }
    }
}
