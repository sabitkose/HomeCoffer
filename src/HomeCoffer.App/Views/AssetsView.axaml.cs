using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace HomeCoffer.App.Views;

public partial class AssetsView : UserControl
{
    public AssetsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ViewModels.AssetsViewModel screen)
            {
                screen.FileSaver = new WindowFileSaver(this);
                screen.PickFile = PickFileAsync;
            }
        };
    }

    private async Task<ViewModels.PickedFile?> PickFileAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }, FilePickerFileTypes.All],
        });
        if (files.Count != 1)
        {
            return null;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return new ViewModels.PickedFile(files[0].Name, copy.ToArray());
    }

    // A dialog is created when Dialog is set: put the keyboard focus in its first field.
    /// <summary>The amount takes the first focus of a trade dialog only while the quantity box is hidden.</summary>
    private void OnTradeAmountAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox { DataContext: ViewModels.TradeEditorViewModel { HasQuantity: false } })
        {
            OnFirstFieldAttached(sender, e);
        }
    }

    private void OnFirstFieldAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus(), Avalonia.Threading.DispatcherPriority.Input);
        }
    }

    /// <summary>A click or tap on a snapshot row outside the date button opens or closes it (the button handles itself, and the keyboard).</summary>
    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ViewModels.SnapshotRowViewModel row } && e.Source is Visual source && source.FindAncestorOfType<Button>(true) is null && row.ToggleCommand.CanExecute(null))
        {
            row.ToggleCommand.Execute(null);
        }
    }

    private double _stripOffset;
    private bool _syncing;

    /// <summary>A table strip scrolled sideways: move every other strip to the same offset.</summary>
    private void OnStripScrolled(object? sender, ScrollChangedEventArgs e)
    {
        // Extent or viewport changes (a new row laying out, a resize) also raise this: only a real sideways move counts.
        if (_syncing || e.OffsetDelta.X == 0 || sender is not ScrollViewer source || source.Offset.X == _stripOffset)
        {
            return;
        }

        _syncing = true;
        try
        {
            _stripOffset = source.Offset.X;
            foreach (var strip in this.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.Classes.Contains("tableStrip") && s != source))
            {
                strip.Offset = new Vector(_stripOffset, strip.Offset.Y);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>A strip created after scrolling (a refresh, a new snapshot) starts at the current offset.</summary>
    private void OnStripAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is ScrollViewer strip)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => strip.Offset = new Vector(_stripOffset, strip.Offset.Y),
                Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }
}
