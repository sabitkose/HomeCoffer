using HomeCoffer.Data;
using HomeCoffer.Sync.Crypto;

namespace HomeCoffer.Sync;

/// <summary>
/// An encrypted backup: the whole state of a database (<see cref="StateSnapshot"/>) sealed with the family key.
/// The associated data is a fixed label, so the file can be renamed and moved freely.
/// </summary>
public static class BackupFile
{
    public const string Extension = "hcbackup";
    private const string Label = "homecoffer-backup";

    public static byte[] Create(BudgetDatabase database, FamilyKey key) =>
        SealedFile.Seal(key, Label, StateSnapshot.Export(database));

    /// <summary>Loads a backup into an empty database; on any result but Ok the database is left empty.</summary>
    public static OpenResult Load(BudgetDatabase empty, ReadOnlySpan<byte> file, FamilyKey key)
    {
        var opened = SealedFile.TryOpen(key, Label, file, out var snapshot);
        if (opened != OpenResult.Ok)
        {
            return opened;
        }

        try
        {
            StateSnapshot.Load(empty, snapshot);
        }
        catch (InvalidDataException)
        {
            return OpenResult.NewerFormat; // it is authentic, so this version just does not understand it
        }

        return OpenResult.Ok;
    }
}
