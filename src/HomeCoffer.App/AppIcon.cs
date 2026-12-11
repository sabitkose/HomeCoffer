using Avalonia.Controls;
using Avalonia.Platform;

namespace HomeCoffer.App;

/// <summary>The window and tray icon: <c>assets/logo.svg</c> rendered to <c>Assets/logo.png</c> (256 px).</summary>
internal static class AppIcon
{
    public static WindowIcon Create()
    {
        using var stream = AssetLoader.Open(new Uri("avares://HomeCoffer.App/Assets/logo.png"));
        return new WindowIcon(stream);
    }
}
