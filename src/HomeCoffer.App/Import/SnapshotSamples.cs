using HomeCoffer.App.Export;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Import;

/// <summary>Small files that show the layout <see cref="SnapshotFiles"/> reads, in the household's main currency.</summary>
internal static class SnapshotSamples
{
    public static string Balances(Currency main)
    {
        var csv = new CsvBuilder().Row("date", "account", "kind", "owner", "liquid", "unit", "amount");
        foreach (var (date, bank, cash, gold) in new[] { ("2026-01-31", "25000", "1500.50", "50"), ("2026-02-28", "27500", "900", "55") })
        {
            csv.Row(date, Strings.Import_SampleBank, "BankAccount", "", "true", main.Code, bank)
                .Row(date, Strings.Import_SampleCash, "Cash", "", "true", main.Code, cash)
                .Row(date, Strings.Import_SampleGold, "Metal", "", "true", "XAU-g", gold);
        }

        return csv.ToString();
    }

    public static string RatesAndDebts(Currency main) => new CsvBuilder()
        .Row("date", "type", "name", "unit", "value", "flag")
        .Row("2026-01-31", "rate", "", "XAU-g", "140", "")
        .Row("2026-01-31", "debt", Strings.Import_SampleDebt, main.Code, "12000", "")
        .Row("2026-02-28", "receivable", Strings.Import_SampleReceivable, main.Code, "3000", "")
        .ToString();
}
