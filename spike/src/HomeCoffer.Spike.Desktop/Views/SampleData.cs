namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Fictional dashboard data: 36 monthly asset counts, split into subtotals, plus debt and a target.</summary>
internal static class SampleData
{
    public static readonly DateTime[] Months = Enumerable.Range(0, 36).Select(i => new DateTime(2024, 1, 1).AddMonths(i)).ToArray();
    public static readonly double[] X = Months.Select(m => m.ToOADate()).ToArray();

    // Subtotals as on the dashboard "distribution" view.
    public static readonly string[] Classes = ["Cash", "Investments", "Valuables", "Receivables"];
    public static readonly double[][] Subtotals = Build([150_000, 300_000, 250_000, 40_000], [1.002, 1.03, 1.02, 1.0], seed: 7);

    public static readonly double[] Gross = Sum(Subtotals);
    public static readonly double[] Debt = Build([400_000], [0.985], seed: 3)[0];
    public static readonly double[] Net = Gross.Zip(Debt, (g, d) => g - d).ToArray();
    public static readonly double[] LiquidNet = Subtotals[0].Zip(Subtotals[1], (a, b) => a + b).Zip(Debt, (l, d) => l - d).ToArray();
    public const double Target = 2_500_000;

    private static double[] Sum(double[][] series) =>
        Enumerable.Range(0, Months.Length).Select(i => series.Sum(s => s[i])).ToArray();

    private static double[][] Build(double[] start, double[] growth, int seed)
    {
        var rnd = new Random(seed);
        return start.Select((s, k) =>
        {
            var v = new double[Months.Length];
            var x = s;
            for (var i = 0; i < v.Length; i++)
            {
                x *= growth[k] + (rnd.NextDouble() - 0.5) * 0.03;
                v[i] = Math.Round(x);
            }
            return v;
        }).ToArray();
    }
}
