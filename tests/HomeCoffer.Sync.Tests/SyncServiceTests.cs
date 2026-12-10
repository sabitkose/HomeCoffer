using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.Sync.Tests;

public sealed class SyncServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hc-sync-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static Item Rent() =>
        new(ItemId.New(), "Rent", ItemKind.Expense, Currency.Parse("TRY"), new Money(100, Currency.Parse("TRY")),
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 1), null, ScheduleEnd.Never));

    [Fact]
    public void SyncNow_sends_new_rows_and_reports_status()
    {
        var folder = new MemorySyncFolder();
        var key = FamilyKey.Generate();
        using var db = BudgetDatabase.OpenInMemory();
        new BudgetStore(db, TimeProvider.System).AddItem(Rent());
        using var service = new SyncService(db, folder, key, TimeProvider.System);

        var report = service.SyncNow();

        Assert.NotNull(report);
        Assert.True(report.Sent > 0);
        Assert.NotNull(service.Status.LastSyncUtc);
        Assert.Null(service.Status.Error);
    }

    [Fact]
    public void A_pass_still_waiting_when_the_service_is_disposed_leaves_the_database_alone()
    {
        var db = BudgetDatabase.OpenInMemory();
        using var waiting = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var service = new SyncService(db, new MemorySyncFolder(), FamilyKey.Generate(), TimeProvider.System,
            invoke: run =>
            {
                waiting.Set();
                release.Wait(TestContext.Current.CancellationToken);
                return run();
            });
        SyncReport? report = null;
        Exception? error = null;
        var thread = new Thread(() => error = Record.Exception(() => report = service.SyncNow()));
        thread.Start();
        Assert.True(waiting.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        service.Dispose();
        db.Dispose();
        release.Set();

        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        Assert.Null(error);
        Assert.Null(report);
    }

    [Fact]
    public void Poke_debounces_into_one_pass_and_a_pass_that_fails_sets_the_error()
    {
        var key = FamilyKey.Generate();
        using var db = BudgetDatabase.OpenInMemory();
        var passes = 0;
        using var done = new ManualResetEventSlim();
        using var service = new SyncService(db, new MemorySyncFolder(), key, TimeProvider.System,
            invoke: _ =>
            {
                Interlocked.Increment(ref passes);
                throw new IOException("folder gone");
            },
            debounce: TimeSpan.FromMilliseconds(50));
        service.Completed += (_, _) => done.Set();

        for (var i = 0; i < 5; i++)
        {
            service.Poke();
        }

        Assert.True(done.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Thread.Sleep(200);
        Assert.Equal(1, passes);
        Assert.Equal("folder gone", service.Status.Error);
    }

    [Fact]
    public void Watcher_notices_a_file_dropped_by_another_device()
    {
        var key = FamilyKey.Generate();
        var folder = new DirectorySyncFolder(_dir);
        Directory.CreateDirectory(_dir);
        FolderSync.CreateFamily(folder, key, TimeProvider.System);
        using var other = BudgetDatabase.OpenInMemory();
        var otherStore = new BudgetStore(other, TimeProvider.System);
        using var mine = BudgetDatabase.OpenInMemory();
        using var service = new SyncService(mine, folder, key, TimeProvider.System, debounce: TimeSpan.FromMilliseconds(50));
        using var done = new ManualResetEventSlim();
        service.Completed += (_, r) =>
        {
            if (r?.Applied > 0)
            {
                done.Set();
            }
        };
        service.Start(_dir, poll: TimeSpan.FromHours(1));

        otherStore.AddItem(Rent());
        new FolderSync(other, folder, key, TimeProvider.System).Sync();

        Assert.True(done.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Single(new BudgetStore(mine, TimeProvider.System).LoadItems());
    }

    [Fact]
    public void SyncSettings_round_trip_and_missing_file_means_off()
    {
        var path = Path.Combine(_dir, "sync.json");
        Assert.Equal(SyncSettings.Off, SyncSettings.Load(path));
        var saved = new SyncSettings(true, "/x/y", new DateTime(2026, 12, 9, 1, 2, 3, DateTimeKind.Utc), "ok");
        saved.Save(path);
        Assert.Equal(saved, SyncSettings.Load(path));
        File.WriteAllText(path, "{ not json");
        Assert.Equal(SyncSettings.Off, SyncSettings.Load(path));
    }

    [Fact]
    public void FileSecretStore_saves_loads_deletes_and_is_private()
    {
        var store = new FileSecretStore(_dir);
        Assert.Null(store.Load("family-key"));
        store.Save("family-key", [1, 2, 3]);
        Assert.Equal(new byte[] { 1, 2, 3 }, store.Load("family-key"));
        store.Save("family-key", [9]);
        Assert.Equal(new byte[] { 9 }, store.Load("family-key"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(_dir, "family-key.secret")));
        }

        store.Delete("family-key");
        Assert.Null(store.Load("family-key"));
        Assert.Throws<ArgumentException>(() => store.Save("../evil", [1]));
    }
}
