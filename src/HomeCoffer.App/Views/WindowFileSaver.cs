using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using HomeCoffer.App.Export;

namespace HomeCoffer.App.Views;

/// <summary>Saves through the system's file dialog of the window that holds <paramref name="owner"/>.</summary>
internal sealed class WindowFileSaver(Control owner) : IFileSaver
{
    public string? LastName { get; private set; }

    public async Task<Stream?> OpenWriteAsync(string suggestedName, string extension)
    {
        if (TopLevel.GetTopLevel(owner)?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            ShowOverwritePrompt = true,
        });
        LastName = file?.Name;
        return file is null ? null : await file.OpenWriteAsync();
    }
}
