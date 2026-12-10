using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace HomeCoffer.App;

/// <summary>The window and tray icon, drawn at start so the repository needs no binary assets.</summary>
internal static class AppIcon
{
    public static WindowIcon Create()
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)), null, new Point(32, 32), 30, 30);
            context.DrawRectangle(Brushes.White, null, new Rect(18, 36, 8, 14));
            context.DrawRectangle(Brushes.White, null, new Rect(29, 26, 8, 24));
            context.DrawRectangle(Brushes.White, null, new Rect(40, 16, 8, 34));
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        stream.Position = 0;
        return new WindowIcon(stream);
    }
}
