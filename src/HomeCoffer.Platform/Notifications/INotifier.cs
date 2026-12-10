namespace HomeCoffer.Platform.Notifications;

/// <summary>Native OS notifications; one implementation per operating system.</summary>
public interface INotifier
{
    /// <summary>
    /// Shows one notification. <paramref name="clicked"/> runs (on any thread) when the user clicks it, where the
    /// operating system reports clicks. Throws when the notification could not be handed to the system.
    /// </summary>
    Task ShowAsync(string title, string body, Action? clicked);
}
