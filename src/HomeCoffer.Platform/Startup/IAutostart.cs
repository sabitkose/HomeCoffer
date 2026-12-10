namespace HomeCoffer.Platform.Startup;

/// <summary>Start-at-login registration; the app is then started with <see cref="MinimizedArgument"/>.</summary>
public interface IAutostart
{
    /// <summary>Tells the app to start in the tray without opening its window.</summary>
    public const string MinimizedArgument = "--minimized";

    /// <summary>Registers the running executable, or removes the registration.</summary>
    void Apply(bool enabled);
}
