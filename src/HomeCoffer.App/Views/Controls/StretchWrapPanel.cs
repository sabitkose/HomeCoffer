using System;
using Avalonia;
using Avalonia.Controls;

namespace HomeCoffer.App.Views.Controls;

/// <summary>
/// Lays children out in equal-width columns that fill the available width.
/// The column count is as many as fit at <see cref="MinItemWidth"/>; each row is as tall as its tallest child.
/// </summary>
public class StretchWrapPanel : Panel
{
    public static readonly StyledProperty<double> MinItemWidthProperty =
        AvaloniaProperty.Register<StretchWrapPanel, double>(nameof(MinItemWidth), 300);

    public static readonly StyledProperty<double> ColumnSpacingProperty =
        AvaloniaProperty.Register<StretchWrapPanel, double>(nameof(ColumnSpacing), 12);

    public static readonly StyledProperty<double> RowSpacingProperty =
        AvaloniaProperty.Register<StretchWrapPanel, double>(nameof(RowSpacing), 12);

    static StretchWrapPanel()
    {
        AffectsMeasure<StretchWrapPanel>(MinItemWidthProperty, ColumnSpacingProperty, RowSpacingProperty);
    }

    public double MinItemWidth
    {
        get => GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    public double RowSpacing
    {
        get => GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    private (int Columns, double ItemWidth) Layout(double width)
    {
        var count = 0;
        foreach (var child in Children)
            if (child.IsVisible)
                count++;
        if (double.IsInfinity(width))
            return (Math.Max(1, count), MinItemWidth);
        // Fewer items than columns keep the column width, so a lone box doesn't stretch across the window.
        var columns = Math.Max(1, (int)((width + ColumnSpacing) / (MinItemWidth + ColumnSpacing)));
        return (columns, Math.Max(0, (width - (columns - 1) * ColumnSpacing) / columns));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, itemWidth) = Layout(availableSize.Width);
        double height = 0, rowHeight = 0;
        var index = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible)
                continue;
            child.Measure(new Size(itemWidth, double.PositiveInfinity));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++index % columns == 0)
            {
                height += rowHeight + RowSpacing;
                rowHeight = 0;
            }
        }
        if (index % columns != 0)
            height += rowHeight;
        else if (index > 0)
            height -= RowSpacing;
        var width = index == 0 ? 0 : columns * itemWidth + (columns - 1) * ColumnSpacing;
        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, itemWidth) = Layout(finalSize.Width);
        var visible = new System.Collections.Generic.List<Control>();
        foreach (var child in Children)
            if (child.IsVisible)
                visible.Add(child);

        double y = 0;
        for (var start = 0; start < visible.Count; start += columns)
        {
            var end = Math.Min(start + columns, visible.Count);
            double rowHeight = 0;
            for (var i = start; i < end; i++)
                rowHeight = Math.Max(rowHeight, visible[i].DesiredSize.Height);
            for (var i = start; i < end; i++)
                visible[i].Arrange(new Rect((i - start) * (itemWidth + ColumnSpacing), y, itemWidth, rowHeight));
            y += rowHeight + RowSpacing;
        }
        return finalSize;
    }
}
