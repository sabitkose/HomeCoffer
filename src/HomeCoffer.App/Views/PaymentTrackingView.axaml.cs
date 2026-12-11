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

    // A press on a reorderable row label; it becomes a drag once the pointer has moved far enough.
    private (RowOrder Row, Point At)? _press;
    private bool _dragging;
    private (Border Line, RowOrder Row)? _drop;

    public PaymentTrackingView()
    {
        InitializeComponent();
        GridScroll.ScrollChanged += (_, _) => StickyShift.X = GridScroll.Offset.X;
        GridScroll.AddHandler(KeyDownEvent, OnGridKeyDown, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnAnyGotFocus);

        // Buttons handle presses and releases themselves, so these listen on the way down.
        GridScroll.AddHandler(PointerPressedEvent, OnGridPressed, RoutingStrategies.Tunnel);
        GridScroll.AddHandler(PointerMovedEvent, OnGridPointerMoved, RoutingStrategies.Tunnel);
        GridScroll.AddHandler(PointerReleasedEvent, OnGridReleased, RoutingStrategies.Tunnel);
        GridScroll.PointerCaptureLost += (_, e) =>
        {
            if (ReferenceEquals(e.Source, GridScroll))
            {
                EndDrag();
            }
        };
        AddHandler(KeyDownEvent, OnReorderKeyDown, RoutingStrategies.Tunnel);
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

    private static RowOrder? LabelOrder(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("rowLabel"))
            is { DataContext: LineRowViewModel { Order: { } order } } ? order : null;

    private void OnGridPressed(object? sender, PointerPressedEventArgs e)
    {
        EndDrag();
        if (e.GetCurrentPoint(GridScroll).Properties.IsLeftButtonPressed && LabelOrder(e.Source) is { } order)
        {
            _press = (order, e.GetPosition(GridScroll));
        }
    }

    private void OnGridPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press)
        {
            return;
        }

        var at = e.GetPosition(GridScroll);
        if (!_dragging)
        {
            if (Math.Abs(at.Y - press.At.Y) < 6)
            {
                return;
            }

            _dragging = true;
            e.Pointer.Capture(GridScroll); // takes the press away from the button, so it does not click
            GridScroll.Cursor = new Cursor(StandardCursorType.DragMove);
        }

        // Near the top or bottom edge the grid scrolls along.
        const double edge = 28;
        if (at.Y < edge || at.Y > GridScroll.Bounds.Height - edge)
        {
            var offset = GridScroll.Offset.Y + (at.Y < edge ? -16 : 16);
            var most = Math.Max(0, GridScroll.Extent.Height - GridScroll.Viewport.Height);
            GridScroll.Offset = GridScroll.Offset.WithY(Math.Clamp(offset, 0, most));
        }

        MarkDrop(press.Row, at);
    }

    private void MarkDrop(RowOrder dragged, Point at)
    {
        ClearDropMark();
        var line = (GridScroll.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors().OfType<Border>()
            .FirstOrDefault(b => b.Classes.Contains("line"));
        if (line is { DataContext: LineRowViewModel { Order: { } target } } && dragged.CanMoveNextTo(target))
        {
            var orders = _screen!.Rows.OfType<LineRowViewModel>().Select(r => r.Order).ToList();
            line.Classes.Add(orders.IndexOf(dragged) < orders.IndexOf(target) ? "dropBelow" : "dropAbove");
            _drop = (line, target);
        }
    }

    private void OnGridReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
        {
            _press = null;
            return;
        }

        var move = _press is { } press && _drop is { } drop ? (press.Row, Target: drop.Row) : ((RowOrder Row, RowOrder Target)?)null;
        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (move is { } m)
        {
            _screen?.Drop(m.Row, m.Target);
        }
    }

    private void EndDrag()
    {
        ClearDropMark();
        _press = null;
        _dragging = false;
        GridScroll.Cursor = null;
    }

    private void ClearDropMark()
    {
        _drop?.Line.Classes.Remove("dropAbove");
        _drop?.Line.Classes.Remove("dropBelow");
        _drop = null;
    }

    private void OnReorderKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _dragging)
        {
            EndDrag();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down)
            || _screen is not { IsDialogOpen: false } || LabelOrder(e.Source) is not { } order)
        {
            return;
        }

        e.Handled = true;
        _screen.MoveBy(order, e.Key == Key.Up ? -1 : 1);

        // The grid is redrawn: put the focus back on the moved line.
        Dispatcher.UIThread.Post(() =>
        {
            var button = GridScroll.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.IsEffectivelyVisible && LabelOrder(b)?.Id == order.Id);
            button?.Focus(NavigationMethod.Directional);
            button?.BringIntoView();
        }, DispatcherPriority.Background);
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
