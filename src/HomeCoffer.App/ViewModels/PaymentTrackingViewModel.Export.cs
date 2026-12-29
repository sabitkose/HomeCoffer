using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Export;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Excel and PDF of the selected year (the screen's rows, with every group open and "Show all" as set) and a CSV of all
/// records of all years.
/// </summary>
public sealed partial class PaymentTrackingViewModel
{
    /// <summary>Asks the person where to save a file; set by the view. Null while no window can ask.</summary>
    public IFileSaver? FileSaver { get; set; }

    [RelayCommand]
    private Task ExportExcel() => ExportAsync("xlsx", stream =>
        XlsxWriter.Write(stream, TrackingExport.Sheet(FullTable()), YearTitle));

    [RelayCommand]
    private Task ExportPdf() => ExportAsync("pdf", stream =>
    {
        using var shown = DisplayText.ShowAmounts(); // hiding is for the screen, not for the file
        TrackingPdf.Write(stream, FullTable(), YearTitle);
    });

    [RelayCommand]
    private async Task ExportRecords() => Notice = await FileExport.SaveAsync(FileSaver, "homecoffer-records.csv", "csv",
        stream => FileExport.WriteCsv(stream, TrackingExport.RecordsCsv(_store))) ?? Notice;

    private string YearTitle => DisplayText.Format(Strings.Export_TrackingTitle, SelectedYear.StartYear);

    private TrackingTable FullTable() => BuildTable(new HashSet<GroupId>());

    private async Task ExportAsync(string extension, Action<Stream> write)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"homecoffer-payments-{SelectedYear.StartYear}.{extension}");
        Notice = await FileExport.SaveAsync(FileSaver, name, extension, write) ?? Notice;
    }
}
