using System.IO.Compression;
using System.Text;
using HomeCoffer.App.Export;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class TrackingExportTests : EditorFixture
{
    private sealed class MemorySaver : IFileSaver
    {
        public MemoryStream Written { get; private set; } = new();

        public string? Suggested { get; private set; }

        public string? LastName => Suggested;

        public Task<Stream?> OpenWriteAsync(string suggestedName, string extension)
        {
            Suggested = suggestedName;
            Written = new MemoryStream(); // ToArray still works after the screen disposes it
            return Task.FromResult<Stream?>(Written);
        }
    }

    private static string SheetXml(MemorySaver saver)
    {
        using var zip = new ZipArchive(new MemoryStream(saver.Written.ToArray()));
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task The_spreadsheet_has_every_line_even_in_a_collapsed_group()
    {
        var saver = new MemorySaver();
        Screen.FileSaver = saver;
        Screen.Rows.OfType<LineRowViewModel>().Single(l => l.Label == "Bills").ToggleCommand!.Execute(null);

        await Screen.ExportExcelCommand.ExecuteAsync(null);

        Assert.Equal("homecoffer-payments-2026.xlsx", saver.Suggested);
        var xml = SheetXml(saver);
        Assert.Contains("Electricity", xml, StringComparison.Ordinal);
        Assert.Contains("Netflix", xml, StringComparison.Ordinal);
        Assert.Contains("<v>15000</v>", xml, StringComparison.Ordinal);
        Assert.NotNull(Screen.Notice);
        // The screen keeps its group closed.
        Assert.DoesNotContain(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Electricity");
    }

    [Fact]
    public void The_records_csv_lists_every_year_oldest_first()
    {
        Store.AddEntry(Electricity.Id, new BudgetMonth(2025, 12), new Money(850.5m, Try), new DateOnly(2025, 12, 20));

        var lines = TrackingExport.RecordsCsv(Store).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
        [
            "type,name,group,currency,month,date,amount,planned,quantity",
            "expense,Electricity,Bills,TRY,2025-12,2025-12-20,850.5,,",
            "expense,Rent,,TRY,2026-01,2026-01-05,15000,15000,",
        ], lines);
    }

    [Fact]
    public async Task The_pdf_is_written_for_the_selected_year()
    {
        var saver = new MemorySaver();
        Screen.FileSaver = saver;

        await Screen.ExportPdfCommand.ExecuteAsync(null);

        Assert.Equal("homecoffer-payments-2026.pdf", saver.Suggested);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(saver.Written.ToArray(), 0, 4), StringComparison.Ordinal);
    }
}
