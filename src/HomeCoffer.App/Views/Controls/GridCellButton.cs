using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace HomeCoffer.App.Views.Controls;

/// <summary>
/// A payment grid cell. Click and Enter open the cell (the button's Command);
/// Space runs <see cref="SpaceCommand"/> instead, to realize a planned entry quickly.
/// </summary>
public class GridCellButton : Button
{
    public static readonly StyledProperty<ICommand?> SpaceCommandProperty =
        AvaloniaProperty.Register<GridCellButton, ICommand?>(nameof(SpaceCommand));

    public ICommand? SpaceCommand
    {
        get => GetValue(SpaceCommandProperty);
        set => SetValue(SpaceCommandProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Space)
        {
            if (SpaceCommand?.CanExecute(null) == true)
            {
                SpaceCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Space)
        {
            e.Handled = true;
            return;
        }

        base.OnKeyUp(e);
    }
}
