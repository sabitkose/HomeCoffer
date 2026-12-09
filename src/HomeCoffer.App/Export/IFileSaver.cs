namespace HomeCoffer.App.Export;

/// <summary>Asks the person where to save a file. The window implements it; tests use a stub.</summary>
public interface IFileSaver
{
    /// <summary>The name of the file the last <see cref="OpenWriteAsync"/> opened.</summary>
    string? LastName { get; }

    /// <summary>The stream to write to, or null when the person cancelled.</summary>
    Task<Stream?> OpenWriteAsync(string suggestedName, string extension);
}
