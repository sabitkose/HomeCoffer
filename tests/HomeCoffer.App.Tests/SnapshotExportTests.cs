using System.IO.Compression;
using System.Text;
using HomeCoffer.App.Export;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class SnapshotExportTests : EditorFixture
{
    private static readonly ValuationUnit TryUnit = ValuationUnit.Of(Try);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private sealed class MemorySaver : IFileSaver
    {
        public MemoryStream? Written { get; private set; }

        public string? LastName => "file.csv";

        public Task<Stream?> OpenWriteAsync(string suggestedName, string extension)
        {
            Written = new MemoryStream(); // ToArray still works after the screen disposes it
            return Task.FromResult<Stream?>(Written);
        }
    }

    private (Asset Wallet, Asset Bank, FamilyMember Mum) Seed()
    {
        var mum = new FamilyMember(FamilyMemberId.New(), "Mum");
        Store.SaveFamilyMembers([mum]);
        var wallet = new Asset(AssetId.New(), "=Mum, wallet", AssetKind.Cash, Lira, Lira) { Owner = mum.Id };
        Store.AddAsset(wallet);
        var bank = AddBank(Store);
        Store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), RateTable.FromShown(TryUnit,
                new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 40m }, [ValuationUnit.Usd]),
            [new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(bank.Id, 36000.5m)],
            [new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Car, loan", new Money(10000, Try), true)]));
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(bank.Id, 30000));
        return (wallet, bank, mum);
    }

    [Fact]
    public void The_balances_csv_has_a_row_per_account_per_count_oldest_first()
    {
        var (_, _, mum) = Seed();
        var assets = Store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);

        var csv = SnapshotExport.BalancesCsv(Store.LoadSnapshots(), assets, [mum]);

        Assert.Equal(
            "date,account,kind,owner,liquid,unit,amount\r\n"
            + "2026-05-01,Bank account,BankAccount,,true,TRY,30000\r\n"
            + "2026-06-01,\"'=Mum, wallet\",Cash,Mum,true,TRY,4000\r\n"
            + "2026-06-01,Bank account,BankAccount,,true,TRY,36000.5\r\n", csv);
    }

    [Fact]
    public void The_rates_and_debts_csv_lists_rates_with_the_by_hand_mark_and_debt_lines()
    {
        Seed();

        var csv = SnapshotExport.RatesAndDebtsCsv(Store.LoadSnapshots());

        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("date,type,name,unit,value,flag", lines[0]);
        Assert.Contains("2026-06-01,rate,,TRY,0.025,by_hand", lines);
        Assert.Contains("2026-06-01,debt,\"Car, loan\",TRY,10000,corrected", lines);
        Assert.Contains(lines, l => l.StartsWith("2026-05-01,rate,", StringComparison.Ordinal));
    }

    [Fact]
    public void The_table_has_the_newest_count_first_with_figures_in_columns_and_totals_per_unit()
    {
        Seed();
        var assets = Store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);

        var sheet = SnapshotExport.Table(Store.LoadSnapshots(), assets, TryUnit, [TryUnit],
            c => c.Account is { } id ? assets[id].Name : c.Line?.Name ?? "total", u => u.Code, ("Date", "Assets", "Debt", "Net worth"));

        Assert.Equal(3, sheet.Rows.Count);
        Assert.Equal("Date", sheet.Rows[0][0]);
        Assert.Equal("Net worth (TRY)", sheet.Rows[0][^1]);
        Assert.Equal(D(2026, 6, 1), sheet.Rows[1][0]);
        Assert.Equal(D(2026, 5, 1), sheet.Rows[2][0]);
        Assert.Equal(30000m, sheet.Rows[2][sheet.Rows[0].ToList().IndexOf("Bank account")]);
        Assert.Equal(40000.5m, sheet.Rows[1][^3]);
        Assert.Equal(30000.5m, sheet.Rows[1][^1]);
        Assert.Null(sheet.Rows[2][sheet.Rows[0].ToList().IndexOf("=Mum, wallet")]);
    }

    [Fact]
    public void The_xlsx_is_a_zip_with_the_sheet_and_escaped_text()
    {
        using var stream = new MemoryStream();
        XlsxWriter.Write(stream, new XlsxSheet([["A & <B>", "n"], [D(2026, 6, 1), 1.5m]]), "Net worth: history");

        using var zip = new ZipArchive(new MemoryStream(stream.ToArray()));
        var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8).ReadToEnd();
        Assert.Contains("A &amp; &lt;B&gt;", sheet, StringComparison.Ordinal);
        Assert.Contains("<c r=\"A2\" s=\"1\"><v>46174</v></c>", sheet, StringComparison.Ordinal);
        Assert.Contains("<c r=\"B2\" s=\"3\"><v>1.5</v></c>", sheet, StringComparison.Ordinal);
        Assert.Contains("name=\"Net worth history\"", new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd(), StringComparison.Ordinal);
        Assert.Equal("AA10", XlsxWriter.Reference(26, 9));
    }

    [Fact]
    public async Task The_screen_commands_write_through_the_file_saver_and_report_it()
    {
        Seed();
        var saver = new MemorySaver();
        var screen = new AssetsViewModel(Store, Time) { FileSaver = saver };

        await screen.ExportBalancesCommand.ExecuteAsync(null);

        var bytes = saver.Written!.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.StartsWith("date,account,kind", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), StringComparison.Ordinal);
        Assert.NotNull(screen.ExportMessage);

        await screen.ExportExcelCommand.ExecuteAsync(null);
        using var zip = new ZipArchive(new MemoryStream(saver.Written!.ToArray()));
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
    }
}
