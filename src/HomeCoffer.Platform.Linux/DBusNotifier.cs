using System.Collections.Concurrent;
using HomeCoffer.Platform.Notifications;
using Tmds.DBus.Protocol;

namespace HomeCoffer.Platform.Linux;

/// <summary>The freedesktop.org notification service on the session D-Bus (KDE, GNOME, XFCE, ...).</summary>
public sealed class DBusNotifier : INotifier, IDisposable
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    private static readonly string[] DefaultAction = ["default", "HomeCoffer"];

    private readonly ConcurrentDictionary<uint, Action> _clicks = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IDisposable? _subscription;

    public async Task ShowAsync(string title, string body, Action? clicked)
    {
        var connection = DBusConnection.Session ?? throw new InvalidOperationException("No D-Bus session bus.");
        await ListenAsync(connection).ConfigureAwait(false);
        var id = await connection.CallMethodAsync(Notify(connection, title, body, clicked is not null),
            static (Message message, object? _) => message.GetBodyReader().ReadUInt32(), null).ConfigureAwait(false);
        if (clicked is not null)
        {
            _clicks[id] = clicked;
        }
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _gate.Dispose();
    }

    private async Task ListenAsync(DBusConnection connection)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _subscription ??= await connection.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Path = ObjectPath, Interface = Service, Member = "ActionInvoked" },
                static (Message message, object? _) => message.GetBodyReader().ReadUInt32(),
                (Notification<uint> signal) =>
                {
                    if (signal.HasValue && _clicks.TryRemove(signal.Value, out var click))
                    {
                        click();
                    }
                }).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static MessageBuffer Notify(DBusConnection connection, string title, string body, bool clickable)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: Service, path: ObjectPath, @interface: Service, member: "Notify",
            signature: "susssasa{sv}i");
        writer.WriteString("HomeCoffer");
        writer.WriteUInt32(0); // replaces no earlier notification
        writer.WriteString("dialog-information");
        writer.WriteString(title);
        // The body may be read as markup.
        writer.WriteString(body.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal));
        // "default" is the click on the notification itself; its label is not shown.
        writer.WriteArray(clickable ? DefaultAction : []);
        writer.WriteDictionaryEnd(writer.WriteDictionaryStart());
        writer.WriteInt32(-1); // the server's default timeout
        return writer.CreateMessage();
    }
}
