using Tmds.DBus.Protocol;

namespace HomeCoffer.Spike.Desktop.Platform;

/// <summary>freedesktop.org notification spec over the session D-Bus (KDE, GNOME, XFCE, ...).</summary>
public sealed class LinuxNotifier : INotifier
{
    public string Backend => "D-Bus org.freedesktop.Notifications";

    public async Task ShowAsync(string title, string body)
    {
        var connection = DBusConnection.Session ?? throw new InvalidOperationException("No D-Bus session bus");
        var id = await connection.CallMethodAsync(
            CreateNotify(connection, title, body),
            (Message m, object? _) => m.GetBodyReader().ReadUInt32(),
            null);
        _ = id;
    }

    private static MessageBuffer CreateNotify(DBusConnection connection, string title, string body)
    {
        using var w = connection.GetMessageWriter();
        w.WriteMethodCallHeader(
            destination: "org.freedesktop.Notifications",
            path: "/org/freedesktop/Notifications",
            @interface: "org.freedesktop.Notifications",
            member: "Notify",
            signature: "susssasa{sv}i");
        w.WriteString("HomeCoffer spike");    // app_name
        w.WriteUInt32(0);                 // replaces_id
        w.WriteString("dialog-information"); // app_icon
        w.WriteString(title);             // summary
        w.WriteString(body);              // body
        w.WriteArray(Array.Empty<string>()); // actions
        var hints = w.WriteDictionaryStart();
        w.WriteDictionaryEnd(hints);
        w.WriteInt32(-1);                 // expire_timeout: server default
        return w.CreateMessage();
    }
}
