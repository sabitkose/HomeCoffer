using System.Runtime.InteropServices;

namespace HomeCoffer.Spike.Core;

public static class CoreChecks
{
    public static string Environment =>
        $"{RuntimeInformation.OSDescription} | {RuntimeInformation.OSArchitecture} | {RuntimeInformation.FrameworkDescription}";

    /// <summary>Runs every UI-independent check. Materializes eagerly so cleanup in iterators runs.</summary>
    public static IReadOnlyList<CheckResult> RunAll() =>
        CryptoChecks.RunAll().Concat(DatabaseChecks.RunAll()).ToList();
}
