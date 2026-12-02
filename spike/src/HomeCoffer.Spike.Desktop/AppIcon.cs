using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace HomeCoffer.Spike.Desktop;

/// <summary>Draws a placeholder icon at runtime so the spike needs no binary assets.</summary>
internal static class AppIcon
{
    public static WindowIcon Create()
    {
        var bmp = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var ctx = bmp.CreateDrawingContext())
        {
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#2E7D32")), null, new Point(32, 32), 30, 30);
            ctx.DrawRectangle(Brushes.White, null, new Rect(18, 36, 8, 14));
            ctx.DrawRectangle(Brushes.White, null, new Rect(29, 26, 8, 24));
            ctx.DrawRectangle(Brushes.White, null, new Rect(40, 16, 8, 34));
        }
        using var ms = new MemoryStream();
        bmp.Save(ms);
        ms.Position = 0;
        return new WindowIcon(ms);
    }
}
