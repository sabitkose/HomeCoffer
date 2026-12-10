using Avalonia.Input;

namespace HomeCoffer.App.Views.Controls;

/// <summary>Where an arrow key goes in the payment grid.</summary>
public static class GridNavigation
{
    /// <summary>
    /// The next reachable cell in the arrow's direction, skipping cells that cannot take focus (and, going up or
    /// down, whole rows without a reachable cell in that month). Null at the edge of the grid.
    /// <c>reachable</c> says per row whether each month cell can take focus.
    /// </summary>
    public static (int Row, int Column)? Move(IReadOnlyList<IReadOnlyList<bool>> reachable, int row, int column, Key key)
    {
        ArgumentNullException.ThrowIfNull(reachable);
        var (down, right) = key switch
        {
            Key.Up => (-1, 0),
            Key.Down => (1, 0),
            Key.Left => (0, -1),
            Key.Right => (0, 1),
            _ => (0, 0),
        };
        if (down == 0 && right == 0)
        {
            return null;
        }

        for (int r = row + down, c = column + right;
             r >= 0 && r < reachable.Count && c >= 0 && c < reachable[r].Count;
             r += down, c += right)
        {
            if (reachable[r][c])
            {
                return (r, c);
            }
        }

        return null;
    }
}
