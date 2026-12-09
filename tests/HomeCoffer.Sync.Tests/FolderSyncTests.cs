using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.Sync.Tests;

public sealed class FolderSyncTests : IDisposable
{
    private static readonly Currency Try = Currency.Parse("TRY");

    private readonly MemorySyncFolder _folder = new();
    private readonly FamilyKey _key = FamilyKey.Generate();
    private readonly List<Device> _devices = [];

    public void Dispose()
    {
        foreach (var device in _devices)
        {
            device.Database.Dispose();
        }
    }

    private Device NewDevice()
    {
        var device = new Device(_folder, _key);
        _devices.Add(device);
        return device;
    }

    private static Item Rent(string name = "Rent", decimal amount = 15000) =>
        new(ItemId.New(), name, ItemKind.Expense, Try, new Money(amount, Try),
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 1), null, ScheduleEnd.Never));

    private static string[] Names(Device d) => [.. d.Store.LoadItems().Select(i => i.Name).Order(StringComparer.Ordinal)];

    [Fact]
    public void A_new_device_joins_and_ends_up_with_the_same_data()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Store.AddItem(Rent("Internet", 500));
        Assert.Equal(2, a.Sync.Sync().Sent);

        var b = NewDevice();
        Assert.Equal(JoinResult.Joined, b.Sync.Join(out var report));

        Assert.Equal(2, report.Applied);
        Assert.Equal(["Internet", "Rent"], Names(b));
    }

    [Fact]
    public void Join_starts_from_the_newest_snapshot_and_then_applies_later_chunks()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Sync.Sync();
        a.Sync.WriteSnapshot();
        a.Store.AddItem(Rent("Internet", 500));
        a.Sync.Sync();
        Assert.Single(_folder.ListFiles("snapshots"));

        var b = NewDevice();
        Assert.Equal(JoinResult.Joined, b.Sync.Join(out var report));

        Assert.Equal(1, report.Applied); // only the row after the snapshot is replayed
        Assert.Equal(["Internet", "Rent"], Names(b));
        Assert.Equal(1, new ChangeLog(b.Database).Position(a.Database.DeviceId) - 1);
    }

    [Fact]
    public void Two_devices_exchange_changes_both_ways_and_syncing_again_does_nothing()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Sync.Sync();
        var b = NewDevice();
        b.Sync.Join(out _);

        b.Store.AddItem(Rent("Water", 300));
        a.Store.AddItem(Rent("Gas", 400));
        b.Sync.Sync();
        a.Sync.Sync();
        b.Sync.Sync();

        Assert.Equal(["Gas", "Rent", "Water"], Names(a));
        Assert.Equal(Names(a), Names(b));
        var again = a.Sync.Sync();
        Assert.Equal((0, 0, 0), (again.Sent, again.Applied, again.Conflicts));
        Assert.Empty(again.Problems);
    }

    [Fact]
    public void The_same_record_changed_on_both_devices_is_a_conflict_and_both_converge()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        var rent = Rent("Rent");
        a.Store.AddItem(rent);
        a.Sync.Sync();
        var b = NewDevice();
        b.Sync.Join(out _);

        a.Store.UpdateItem(rent with { Name = "Rent A" });
        b.Store.UpdateItem(rent with { Name = "Rent B" });
        var first = a.Sync.Sync();
        var second = b.Sync.Sync();
        var third = a.Sync.Sync();

        Assert.Equal(2, first.Conflicts + second.Conflicts + third.Conflicts); // each device notices it once
        Assert.Equal(Names(a), Names(b));
        Assert.Equal(1, new ChangeLog(a.Database).UnresolvedConflicts);
        Assert.Equal(1, new ChangeLog(b.Database).UnresolvedConflicts);
    }

    [Fact]
    public void A_tampered_chunk_is_reported_and_not_applied()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Sync.Sync();
        var path = _folder.Files.Keys.Single(k => k.EndsWith(".log", StringComparison.Ordinal));
        _folder.Files[path][^1] ^= 1;
        var b = NewDevice();

        Assert.Equal(JoinResult.Joined, b.Sync.Join(out var report));

        Assert.Equal(new SyncProblem(path, ProblemKind.NotAuthentic), Assert.Single(report.Problems));
        Assert.Empty(Names(b));
    }

    [Fact]
    public void A_chunk_copied_into_another_devices_folder_is_refused()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Sync.Sync();
        var path = _folder.Files.Keys.Single(k => k.EndsWith(".log", StringComparison.Ordinal));
        var forged = $"devices/{Guid.NewGuid():D}/{Path.GetFileName(path)}";
        _folder.Files[forged] = _folder.Files[path];
        var b = NewDevice();

        b.Sync.Join(out var report);

        Assert.Contains(new SyncProblem(forged, ProblemKind.NotAuthentic), report.Problems);
        Assert.Equal(["Rent"], Names(b));
    }

    [Fact]
    public void A_missing_chunk_holds_back_later_ones_until_it_arrives()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("One"));
        a.Sync.Sync();
        a.Store.AddItem(Rent("Two"));
        a.Sync.Sync();
        var paths = _folder.Files.Keys.Where(k => k.EndsWith(".log", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        var first = _folder.Files[paths[0]];
        _folder.Files.Remove(paths[0]);
        var b = NewDevice();

        b.Sync.Join(out _);
        Assert.Empty(Names(b));

        _folder.Files[paths[0]] = first;
        var report = b.Sync.Sync();
        Assert.Equal(2, report.Applied);
        Assert.Equal(["One", "Two"], Names(b));
    }

    [Fact]
    public void A_file_that_cannot_be_read_yet_is_tried_again_next_time()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        a.Store.AddItem(Rent("Rent"));
        a.Sync.Sync();
        var path = _folder.Files.Keys.Single(k => k.EndsWith(".log", StringComparison.Ordinal));
        var b = NewDevice();
        _folder.Locked.Add(path);

        b.Sync.Join(out var report);
        Assert.Contains(new SyncProblem(path, ProblemKind.Unreadable), report.Problems);
        Assert.Empty(Names(b));

        _folder.Locked.Clear();
        Assert.Equal(1, b.Sync.Sync().Applied);
    }

    [Fact]
    public void Joining_is_refused_with_a_wrong_key_no_family_or_existing_data()
    {
        var b = NewDevice();
        Assert.Equal(JoinResult.NoFamily, b.Sync.Join(out _));

        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        Assert.Equal(JoinResult.WrongKey, new FolderSync(b.Database, _folder, FamilyKey.Generate(), TimeProvider.System).Join(out _));

        b.Store.AddItem(Rent("Mine"));
        Assert.Equal(JoinResult.DatabaseNotEmpty, b.Sync.Join(out _));
        Assert.Equal(["Mine"], Names(b));
    }

    [Fact]
    public void A_snapshot_is_written_when_the_500_row_mark_is_crossed()
    {
        var a = NewDevice();
        FolderSync.CreateFamily(_folder, _key, TimeProvider.System);
        for (var i = 0; i < 499; i++)
        {
            a.Store.AddItem(Rent("Item " + i));
        }

        a.Sync.Sync();
        Assert.Empty(_folder.ListFiles("snapshots"));

        a.Store.AddItem(Rent("Item 499"));
        a.Sync.Sync();
        Assert.Single(_folder.ListFiles("snapshots"));
    }

    [Fact]
    public void Directory_folder_writes_once_hides_temp_files_and_stays_inside_its_root()
    {
        var root = Path.Combine(Path.GetTempPath(), "homecoffer-sync-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new DirectorySyncFolder(root);
            folder.Write("devices/x/1.log", [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(root, "devices", "x", "2.log.tmp"), [9]);

            Assert.Equal(["x"], folder.ListDirectories("devices"));
            Assert.Equal(["1.log"], folder.ListFiles("devices/x"));
            Assert.Equal([1, 2, 3], folder.Read("devices/x/1.log"));
            Assert.Null(folder.Read("devices/x/none.log"));
            Assert.Empty(folder.ListFiles("nothing"));
            Assert.Throws<IOException>(() => folder.Write("devices/x/1.log", [4]));
            Assert.Throws<ArgumentException>(() => folder.Read("../secret"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private sealed class Device
    {
        public Device(ISyncFolder folder, FamilyKey key)
        {
            Database = BudgetDatabase.OpenInMemory();
            Store = new BudgetStore(Database, TimeProvider.System);
            Sync = new FolderSync(Database, folder, key, TimeProvider.System);
        }

        public BudgetDatabase Database { get; }

        public BudgetStore Store { get; }

        public FolderSync Sync { get; }
    }
}
