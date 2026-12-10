using HomeCoffer.Data;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.Sync;

/// <summary>What the status line shows.</summary>
public sealed record SyncStatus(DateTime? LastSyncUtc, int Conflicts, IReadOnlyList<SyncProblem> Problems, string? Error);

/// <summary>
/// Runs <see cref="FolderSync"/> passes: on start, shortly after a local write (<c>Poke()</c>, debounced), when the
/// folder changes (watcher) and every 30 s as a fallback for mounts that raise no events. Passes never overlap.
/// </summary>
public sealed class SyncService : IDisposable
{
    public static readonly TimeSpan DefaultDebounce = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan DefaultPoll = TimeSpan.FromSeconds(30);

    private readonly BudgetDatabase _database;
    private readonly ISyncFolder _folder;
    private readonly FamilyKey _key;
    private readonly TimeProvider _time;
    private readonly Func<Func<SyncReport>, SyncReport> _invoke;
    private readonly TimeSpan _debounce;
    private readonly object _gate = new();
    private readonly object _passGate = new(); // held while a pass touches the database
    private readonly List<FileSystemWatcher> _watchers = [];
    private ITimer? _poll;
    private ITimer? _later;
    private bool _running;
    private bool _again;
    private bool _disposed;

    // invoke: runs a pass where the database may be used (the UI thread); defaults to the calling thread.
    public SyncService(BudgetDatabase database, ISyncFolder folder, FamilyKey key, TimeProvider time,
        Func<Func<SyncReport>, SyncReport>? invoke = null, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(time);
        _database = database;
        _folder = folder;
        _key = key;
        _time = time;
        _invoke = invoke ?? (run => run());
        _debounce = debounce ?? DefaultDebounce;
    }

    public SyncStatus Status { get; private set; } = new(null, 0, [], null);

    /// <summary>Raised after every pass (also failed ones), from the thread that ran it.</summary>
    public event Action<SyncStatus, SyncReport?>? Completed;

    /// <summary>Starts the pass timers and, when <paramref name="watchPath"/> is a real folder, a watcher on it.</summary>
    public void Start(string? watchPath = null, TimeSpan? poll = null)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _poll ??= _time.CreateTimer(_ => Poke(TimeSpan.Zero), null, TimeSpan.Zero, poll ?? DefaultPoll);
            if (watchPath is not null && Directory.Exists(watchPath) && _watchers.Count == 0)
            {
                var watcher = new FileSystemWatcher(watchPath) { IncludeSubdirectories = true, EnableRaisingEvents = true };
                watcher.Created += (_, _) => Poke(_debounce);
                watcher.Changed += (_, _) => Poke(_debounce);
                watcher.Renamed += (_, _) => Poke(_debounce);
                _watchers.Add(watcher);
            }
        }
    }

    /// <summary>Asks for a pass soon (after the debounce); many calls in a row make one pass.</summary>
    public void Poke() => Poke(_debounce);

    private void Poke(TimeSpan delay)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _later?.Dispose();
            _later = _time.CreateTimer(_ => RunPass(), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Runs a pass now and returns its report; <c>null</c> when it failed or another pass is running (that one is repeated).</summary>
    public SyncReport? SyncNow() => RunPass();

    private SyncReport? RunPass()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (_running)
            {
                _again = true; // changes arrived mid-pass: go once more afterwards
                return null;
            }

            _running = true;
        }

        SyncReport? report = null;
        try
        {
            while (true)
            {
                try
                {
                    var conflicts = 0;
                    report = _invoke(() =>
                    {
                        lock (_passGate)
                        {
                            lock (_gate)
                            {
                                if (_disposed)
                                {
                                    throw new OperationCanceledException(); // the database may be closed by now
                                }
                            }

                            var result = new FolderSync(_database, _folder, _key, _time).Sync();
                            conflicts = new ChangeLog(_database).UnresolvedConflicts;
                            return result;
                        }
                    });
                    Status = new SyncStatus(_time.GetUtcNow().UtcDateTime, conflicts, report.Problems, null);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    report = null;
                    Status = Status with { Error = e.Message };
                }

                Completed?.Invoke(Status, report);
                lock (_gate)
                {
                    if (!_again)
                    {
                        _running = false;
                        return report;
                    }

                    _again = false;
                }
            }
        }
        catch
        {
            lock (_gate)
            {
                _running = false;
            }

            throw;
        }
    }

    /// <summary>Stops syncing. Waits for a pass that is using the database, so the database can be closed afterwards.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _poll?.Dispose();
            _later?.Dispose();
            foreach (var watcher in _watchers)
            {
                watcher.Dispose();
            }

            _watchers.Clear();
        }

        // Outside _gate: a running pass takes _gate while holding _passGate.
        lock (_passGate)
        {
        }
    }
}
