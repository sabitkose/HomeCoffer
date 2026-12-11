using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HomeCoffer.App.ViewModels;
using HomeCoffer.App.Views.Controls;

namespace HomeCoffer.App.Views;

public partial class PaymentTrackingView : UserControl
{
    private PaymentTrackingViewModel? _screen;

    // The cell the keyboard was last on: redrawing the grid replaces the buttons, so focus is put back by position.
    private (int Row, int Column)? _current;

    private TextBox? _searchBox;

    public PaymentTrackingView()
    {
        InitializeComponent();
        GridScroll.ScrollChanged += (_, _) => StickyShift.X = GridScroll.Offset.X;
        GridScroll.AddHandler(KeyDownEvent, OnGridKeyDown, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnAnyGotFocus);
    }

    // The label column is moved back by the horizontal scroll offset, so it stays in view.
    private TranslateTransform StickyShift => (TranslateTransform)Resources["StickyShift"]!;

    private double LabelWidth => (double)Resources["LabelWidth"]!;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_screen is not null)
        {
            _screen.PropertyChanged -= OnScreenChanged;
        }

        _screen = DataContext as PaymentTrackingViewModel;
        if (_screen is not null)
        {
            _screen.PropertyChanged += OnScreenChanged;
            _screen.FileSaver = new WindowFileSaver(this);
        }
    }

    private void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaymentTrackingViewModel.IsDialogOpen) && _screen is { IsDialogOpen: false })
        {
            RestoreFocusLater();
        }
        else if (e.PropertyName == nameof(PaymentTrackingViewModel.Details) && _screen is { Details: null, Search: not null })
        {
            // Back from a result's cell: without focus inside the search, Escape would not reach it.
            Dispatcher.UIThread.Post(() => _searchBox?.Focus(), DispatcherPriority.Background);
        }
    }

    private void OnAnyGotFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is GridCellButton cell)
        {
            var rows = Rows();
            var row = rows.FindIndex(r => r.Contains(cell));
            _current = row < 0 ? null : (row, Array.IndexOf(rows[row], cell));
        }
        else if (_screen is { IsDialogOpen: false })
        {
            _current = null;
        }
    }

    private void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not GridCellButton || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Space)
        {
            RestoreFocusLater(); // realizing the entry redraws the grid
            return;
        }

        if (e.Key is not (Key.Up or Key.Down or Key.Left or Key.Right) || _current is not { } from)
        {
            return;
        }

        e.Handled = true; // the arrows move between cells, they do not scroll
        var rows = Rows();
        var reachable = rows.Select(r => (IReadOnlyList<bool>)r.Select(c => c.Focusable).ToArray()).ToArray();
        if (GridNavigation.Move(reachable, from.Row, from.Column, e.Key) is { } to)
        {
            FocusCell(rows[to.Row][to.Column]);
        }
    }

    private void RestoreFocusLater()
    {
        if (_current is not { } wanted)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            var rows = Rows();
            if (_screen is { IsDialogOpen: false } && wanted.Row < rows.Count && wanted.Column < rows[wanted.Row].Length)
            {
                FocusCell(rows[wanted.Row][wanted.Column]);
            }
        }, DispatcherPriority.Background);
    }

    private List<GridCellButton[]> Rows() =>
        [.. GridScroll.GetVisualDescendants().OfType<GridCellButton>()
            .GroupBy(c => c.FindAncestorOfType<ItemsControl>())
            .Select(g => g.ToArray())];

    private void FocusCell(GridCellButton cell)
    {
        cell.Focus(NavigationMethod.Directional);
        cell.BringIntoView();
        UpdateLayout();

        // The viewport check does not know about the sticky column: pull a cell out from under it.
        if (cell.TranslatePoint(default, GridScroll) is { } position && position.X < LabelWidth)
        {
            GridScroll.Offset = GridScroll.Offset.WithX(Math.Max(0, GridScroll.Offset.X - (LabelWidth - position.X)));
        }
    }

    // The item dialog and the search are created on demand: put the keyboard focus in their first field.
    private void OnFirstFieldAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
        }
    }

    private void OnSearchBoxAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _searchBox = sender as TextBox;
        OnFirstFieldAttached(sender, e);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _screen is { Details: null })
        {
            _screen.CloseSearchCommand.Execute(null);
            e.Handled = true;
        }
    }
}
