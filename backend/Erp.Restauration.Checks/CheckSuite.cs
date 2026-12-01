using System.Text.Json;

namespace Erp.Restauration.Checks;

public sealed class CheckSuite
{
    readonly List<object> results = [];
    public int Failed { get; private set; }
    public int Passed { get; private set; }

    public async Task Check(string name, Func<Task> check)
    {
        try
        {
            await check();
            Passed++;
            results.Add(new { name, status = "passed" });
            Console.WriteLine($"ok   {name}");
        }
        catch (Exception ex)
        {
            Failed++;
            results.Add(new { name, status = "failed", error = ex.Message });
            Console.WriteLine($"FAIL {name}: {ex.Message}");
        }
    }

    public Task Check(string name, Action check) => Check(name, () => { check(); return Task.CompletedTask; });
    public void Skip(string name, string reason)
    {
        results.Add(new { name, status = "skipped", reason });
        Console.WriteLine($"SKIP {name}: {reason}");
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new { passed = Passed, failed = Failed, results }, new JsonSerializerOptions { WriteIndented = true }));

    public static void Equal<T>(T expected, T actual, string context = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
    }
    public static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    public static void Throws<T>(Action action, string context) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"{context}: expected {typeof(T).Name}");
    }
}
