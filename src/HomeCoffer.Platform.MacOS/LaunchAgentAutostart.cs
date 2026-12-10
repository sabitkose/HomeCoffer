using System.Security;
using HomeCoffer.Platform.Startup;

namespace HomeCoffer.Platform.MacOS;

/// <summary>A per-user LaunchAgent.</summary>
public sealed class LaunchAgentAutostart(string executable) : IAutostart
{
    private static string EntryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", "org.homecoffer.app.plist");

    public void Apply(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(EntryPath))
            {
                File.Delete(EntryPath);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
        File.WriteAllText(EntryPath, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>Label</key><string>org.homecoffer.app</string>
              <key>ProgramArguments</key><array><string>{SecurityElement.Escape(executable)}</string><string>{IAutostart.MinimizedArgument}</string></array>
              <key>RunAtLoad</key><true/>
            </dict></plist>
            """);
    }
}
