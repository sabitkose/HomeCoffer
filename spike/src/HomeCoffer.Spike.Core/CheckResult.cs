namespace HomeCoffer.Spike.Core;

/// <summary>Outcome of a single platform check.</summary>
public sealed record CheckResult(string Area, string Name, bool Passed, string Detail, TimeSpan Elapsed)
{
    public override string ToString() =>
        $"[{(Passed ? "PASS" : "FAIL")}] {Area} / {Name} ({Elapsed.TotalMilliseconds:F0} ms): {Detail}";
}

internal static class Check
{
    /// <summary>Runs a check body, timing it and turning exceptions into failures.</summary>
    public static CheckResult Run(string area, string name, Func<string> body)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var detail = body();
            return new CheckResult(area, name, true, detail, sw.Elapsed);
        }
        catch (Exception ex)
        {
            return new CheckResult(area, name, false, $"{ex.GetType().Name}: {ex.Message}", sw.Elapsed);
        }
    }

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
