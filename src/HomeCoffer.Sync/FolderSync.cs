using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeCoffer.Data;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.Sync;

/// <summary>Why a file in the folder was not used.</summary>
public enum ProblemKind
{
    /// <summary>It does not open with this family's key at this path: tampered, damaged, moved or from another family.</summary>
    NotAuthentic,

    /// <summary>It was written by a newer version of HomeCoffer.</summary>
    NewerFormat,

    /// <summary>It could not be read right now (still syncing); tried again next time.</summary>
    Unreadable,

    /// <summary>It opened but its content is not what its name says, or not understood.</summary>
    Invalid,
}

public sealed record SyncProblem(string Path, ProblemKind Kind);

/// <summary>What one pass did.</summary>
/// <param name="Sent">Own change-log rows written to the folder.</param>
/// <param name="Applied">Other devices' rows applied here (conflicting ones included).</param>
/// <param name="Conflicts">How many of the applied rows conflicted.</param>
/// <param name="Problems">Files that were skipped.</param>
public sealed record SyncReport(int Sent, int Applied, int Conflicts, IReadOnlyList<SyncProblem> Problems);

public enum JoinResult
{
    Joined,
    /// <summary>The folder holds no family yet.</summary>
    NoFamily,
    /// <summary>The key does not open the folder's <c>family.json</c>.</summary>
    WrongKey,
    NewerFormat,
    /// <summary>This device already has data; export first and join with a clean install.</summary>
    DatabaseNotEmpty,
}

/// <summary>
/// Moves change-log rows between one database and the shared folder: writes this device's new rows as encrypted
/// chunks, applies other devices' chunks, and writes/loads snapshots. One instance per pass; not thread safe.
/// </summary>
public sealed class FolderSync(BudgetDatabase database, ISyncFolder folder, FamilyKey key, TimeProvider time)
{
    public const string FamilyFile = "family.json";
    public const int SnapshotEvery = 500;
    private const int ChunkRows = 200;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    private readonly ChangeLog _log = new(database);

    /// <summary>Creates the family file in an empty folder.</summary>
    public static void CreateFamily(ISyncFolder folder, FamilyKey key, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(time);
        var family = new FamilyDto(1, Guid.NewGuid(), time.GetUtcNow().UtcDateTime);
        folder.Write(FamilyFile, SealedFile.Seal(key, FamilyFile, JsonSerializer.SerializeToUtf8Bytes(family, Json)));
    }

    /// <summary>True when the folder already holds a family (a device should join, not create).</summary>
    public static bool HasFamily(ISyncFolder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return folder.ListFiles("").Contains(FamilyFile);
    }

    /// <summary>Checks that <paramref name="key"/> belongs to the family in the folder.</summary>
    public static JoinResult CheckKey(ISyncFolder folder, FamilyKey key)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(key);
        if (!HasFamily(folder))
        {
            return JoinResult.NoFamily;
        }

        var file = folder.Read(FamilyFile);
        if (file is null)
        {
            return JoinResult.NoFamily;
        }

        return SealedFile.TryOpen(key, FamilyFile, file, out _) switch
        {
            OpenResult.Ok => JoinResult.Joined,
            OpenResult.NewerFormat => JoinResult.NewerFormat,
            _ => JoinResult.WrongKey,
        };
    }

    /// <summary>Starts a clean install from the newest snapshot in the folder (if any), then applies every chunk.</summary>
    public JoinResult Join(out SyncReport report)
    {
        report = new SyncReport(0, 0, 0, []);
        var check = CheckKey(folder, key);
        if (check != JoinResult.Joined)
        {
            return check;
        }

        if (!StateSnapshot.IsEmpty(database))
        {
            return JoinResult.DatabaseNotEmpty;
        }

        var problems = new List<SyncProblem>();
        foreach (var name in folder.ListFiles("snapshots").Where(n => n.EndsWith(".snap", StringComparison.Ordinal))
                     .OrderByDescending(SnapshotStamp, StringComparer.Ordinal).ThenByDescending(n => n, StringComparer.Ordinal))
        {
            var path = "snapshots/" + name;
            if (TryOpen(path, problems) is not { } bytes)
            {
                continue;
            }

            try
            {
                StateSnapshot.Load(database, bytes);
                break;
            }
            catch (InvalidDataException)
            {
                problems.Add(new SyncProblem(path, ProblemKind.Invalid));
            }
        }

        var pulled = Pull(problems);
        report = new SyncReport(0, pulled.Applied, pulled.Conflicts, [.. problems.Distinct()]);
        return JoinResult.Joined;
    }

    /// <summary>One pass: send own new rows, apply others', and write a snapshot when 500 more rows went out.</summary>
    public SyncReport Sync()
    {
        var problems = new List<SyncProblem>();
        var sent = Push(out var snapshotDue);
        var pulled = Pull(problems);
        if (snapshotDue)
        {
            WriteSnapshot();
        }

        return new SyncReport(sent, pulled.Applied, pulled.Conflicts, [.. problems.Distinct()]);
    }

    /// <summary>Writes the full current state as a snapshot (a no-op if this device already wrote one this second).</summary>
    public void WriteSnapshot()
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{_log.DeviceId:D}-{time.GetUtcNow():yyyyMMddHHmmss}.snap");
        var path = "snapshots/" + name;
        try
        {
            folder.Write(path, SealedFile.Seal(key, path, StateSnapshot.Export(database)));
        }
        catch (IOException)
        {
            // Same name already there: that snapshot is as good as this one.
        }
    }

    private int Push(out bool snapshotDue)
    {
        var me = _log.DeviceId;
        var directory = DeviceDirectory(me);
        var sentUpTo = folder.ListFiles(directory).Select(ParseChunkName).Where(c => c is not null).Select(c => c!.Value.Last).DefaultIfEmpty(0).Max();
        var sent = 0;
        var last = sentUpTo;
        while (_log.Read(me, last, ChunkRows) is { Count: > 0 } rows)
        {
            var first = rows[0].Seq;
            last = rows[^1].Seq;
            var path = string.Create(CultureInfo.InvariantCulture, $"{directory}/{first:D8}-{last:D8}.log");
            var dtos = rows.Select(r => new RowDto(r.Id, r.Seq, r.AtUtc, r.Kind, r.Payload,
                r.Seen.ToDictionary(p => p.Key.ToString("D"), p => p.Value))).ToList();
            folder.Write(path, SealedFile.Seal(key, path, JsonSerializer.SerializeToUtf8Bytes(dtos, Json)));
            sent += rows.Count;
        }

        snapshotDue = sent > 0 && last / SnapshotEvery > sentUpTo / SnapshotEvery;
        return sent;
    }

    private (int Applied, int Conflicts) Pull(List<SyncProblem> problems)
    {
        var chunks = new Dictionary<string, List<RowDto>?>();
        var applied = 0;
        var conflicts = 0;
        bool progress;
        do
        {
            progress = false;
            foreach (var directory in folder.ListDirectories("devices"))
            {
                if (!Guid.TryParseExact(directory, "D", out var device) || device == _log.DeviceId)
                {
                    continue;
                }

                var position = _log.Position(device);
                var blocked = false;
                foreach (var name in folder.ListFiles("devices/" + directory).OrderBy(n => n, StringComparer.Ordinal))
                {
                    if (blocked || ParseChunkName(name) is not { } range || range.Last <= position)
                    {
                        continue;
                    }

                    var path = "devices/" + directory + "/" + name;
                    if (!chunks.TryGetValue(path, out var rows))
                    {
                        rows = ReadChunk(path, range, problems);
                        if (rows is not null)
                        {
                            chunks[path] = rows;
                        }
                        else if (!problems.Any(p => p.Path == path && p.Kind == ProblemKind.Unreadable))
                        {
                            chunks[path] = null; // a bad file is reported once and skipped
                        }
                    }

                    foreach (var dto in rows ?? [])
                    {
                        if (dto.Seq <= position)
                        {
                            continue;
                        }

                        ApplyOutcome outcome;
                        try
                        {
                            outcome = _log.Apply(ToRecord(device, dto));
                        }
                        catch (Exception e) when (e is InvalidDataException or JsonException or FormatException)
                        {
                            problems.Add(new SyncProblem(path, ProblemKind.Invalid));
                            blocked = true;
                            break;
                        }

                        if (outcome == ApplyOutcome.NotYet)
                        {
                            blocked = true;
                            break;
                        }

                        if (outcome is ApplyOutcome.Applied or ApplyOutcome.Conflict)
                        {
                            applied++;
                            progress = true;
                            position = dto.Seq;
                            conflicts += outcome == ApplyOutcome.Conflict ? 1 : 0;
                        }
                    }
                }
            }
        }
        while (progress);
        return (applied, conflicts);
    }

    private List<RowDto>? ReadChunk(string path, (long First, long Last) range, List<SyncProblem> problems)
    {
        if (TryOpen(path, problems) is not { } bytes)
        {
            return null;
        }

        try
        {
            var rows = JsonSerializer.Deserialize<List<RowDto>>(bytes, Json);
            if (rows is { Count: > 0 } && rows[0].Seq == range.First && rows[^1].Seq == range.Last
                && rows.Zip(rows.Skip(1), (a, b) => b.Seq == a.Seq + 1).All(ok => ok))
            {
                return rows;
            }
        }
        catch (JsonException)
        {
        }

        problems.Add(new SyncProblem(path, ProblemKind.Invalid));
        return null;
    }

    private byte[]? TryOpen(string path, List<SyncProblem> problems)
    {
        byte[]? file;
        try
        {
            file = folder.Read(path);
        }
        catch (IOException)
        {
            problems.Add(new SyncProblem(path, ProblemKind.Unreadable));
            return null;
        }

        if (file is null)
        {
            return null;
        }

        switch (SealedFile.TryOpen(key, path, file, out var plain))
        {
            case OpenResult.Ok:
                return plain;
            case OpenResult.NewerFormat:
                problems.Add(new SyncProblem(path, ProblemKind.NewerFormat));
                return null;
            default:
                problems.Add(new SyncProblem(path, ProblemKind.NotAuthentic));
                return null;
        }
    }

    private static ChangeRecord ToRecord(Guid device, RowDto row) =>
        new(row.Id, device, row.Seq, row.At, row.Kind, row.Payload, row.Seen.ToDictionary(p => Guid.Parse(p.Key), p => p.Value));

    private static string DeviceDirectory(Guid device) => "devices/" + device.ToString("D");

    private static (long First, long Last)? ParseChunkName(string name)
    {
        var parts = name.Split('.', '-');
        return parts.Length == 3 && parts[2] == "log"
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last) && first <= last
            ? (first, last)
            : null;
    }

    // "<device-guid>-<yyyyMMddHHmmss>.snap": the stamp is what orders snapshots of different devices.
    private static string SnapshotStamp(string name) => name.Length > 20 ? name[^19..^5] : name;

    private sealed record FamilyDto(int Format, Guid FamilyId, DateTime CreatedUtc);

    private sealed record RowDto(Guid Id, long Seq, string At, string Kind, string Payload, Dictionary<string, long> Seen);
}
