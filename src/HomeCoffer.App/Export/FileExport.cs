using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;

namespace HomeCoffer.App.Export;

internal static class FileExport
{
    /// <summary>Asks for a file and writes it. Returns what to tell the person; null when nothing happened (no window, cancelled).</summary>
    public static async Task<string?> SaveAsync(IFileSaver? saver, string suggestedName, string extension, Action<Stream> write)
    {
        if (saver is null)
        {
            return null;
        }

        try
        {
            using var stream = await saver.OpenWriteAsync(suggestedName, extension);
            if (stream is null)
            {
                return null;
            }

            write(stream);
            return DisplayText.Format(Strings.Export_Done, saver.LastName ?? suggestedName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DisplayText.Format(Strings.Export_Failed, e.Message);
        }
    }

    /// <summary>UTF-8 with a byte order mark, so Excel reads accents right.</summary>
    public static void WriteCsv(Stream stream, string text) =>
        stream.Write([.. System.Text.Encoding.UTF8.GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(text)]);
}
