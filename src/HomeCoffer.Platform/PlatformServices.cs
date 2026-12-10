using HomeCoffer.Platform.Notifications;
using HomeCoffer.Platform.Startup;

namespace HomeCoffer.Platform;

/// <summary>What the desktop head offers the app; null where the operating system has no support.</summary>
public sealed record PlatformServices(INotifier? Notifier = null, IAutostart? Autostart = null);
