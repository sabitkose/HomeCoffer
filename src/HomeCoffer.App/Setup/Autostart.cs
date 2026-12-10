using HomeCoffer.Platform.Startup;

namespace HomeCoffer.App.Setup;

internal static class Autostart
{
    /// <summary>Writes or removes the login entry; a system that refuses leaves the app as it was.</summary>
    public static void Apply(IAutostart? autostart, bool enabled)
    {
        try
        {
            autostart?.Apply(enabled);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            System.Diagnostics.Trace.TraceWarning("Start at login not changed: " + error.Message);
        }
    }
}
