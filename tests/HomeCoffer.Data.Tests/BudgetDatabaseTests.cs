using System.Globalization;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data.Tests;

public sealed class BudgetDatabaseTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "homecoffer-tests", Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_folder, "nested", "homecoffer.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void New_database_is_at_the_latest_schema_version()
    {
        using var database = BudgetDatabase.OpenInMemory();

        Assert.Equal(10, BudgetDatabase.LatestVersion);
        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM change_log;"));
    }

    [Fact]
    public void Foreign_keys_are_enforced()
    {
        using var database = BudgetDatabase.OpenInMemory();

        Assert.Equal(1L, database.Scalar("PRAGMA foreign_keys;"));
    }

    [Fact]
    public void File_database_creates_its_folder_and_keeps_its_device_id_across_reopening()
    {
        Guid first;
        using (var database = BudgetDatabase.OpenFile(DbPath))
        {
            first = database.DeviceId;
        }

        using var reopened = BudgetDatabase.OpenFile(DbPath);

        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(first, reopened.DeviceId);
        Assert.Equal(1L, reopened.Scalar("SELECT COUNT(*) FROM device;"));
    }

    [Fact]
    public void Database_from_a_newer_app_version_is_refused_and_left_untouched()
    {
        var newer = BudgetDatabase.LatestVersion + 1;
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {newer};");
            command.ExecuteNonQuery();
        }

        var error = Assert.Throws<InvalidOperationException>(() => BudgetDatabase.OpenFile(DbPath));

        Assert.Contains("newer", error.Message, StringComparison.Ordinal);
        using var check = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        check.Open();
        using var version = check.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        Assert.Equal((long)newer, version.ExecuteScalar());
        using var journal = check.CreateCommand();
        journal.CommandText = "PRAGMA journal_mode;";
        Assert.NotEqual("wal", (string?)journal.ExecuteScalar());
    }

    [Fact]
    public void New_database_has_the_default_period_settings_stored()
    {
        using var database = BudgetDatabase.OpenInMemory();

        Assert.Equal("1", database.Scalar("SELECT value FROM settings WHERE key = 'month_start_day';"));
        Assert.Equal("1", database.Scalar("SELECT value FROM settings WHERE key = 'year_start_month';"));
        Assert.Equal(2L, database.Scalar("SELECT COUNT(*) FROM settings;"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM change_log;"));
    }

    [Fact]
    public void Default_path_is_in_the_local_application_data_folder()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeCoffer", "homecoffer.db");

        Assert.Equal(expected, BudgetDatabase.DefaultPath);
    }
    [Fact]
    public void Copying_replaces_the_file_with_the_whole_database()
    {
        using (var old = BudgetDatabase.OpenFile(DbPath))
        {
            StoreFixture.NewStore(old).SaveCountry("US");
        }

        using var staging = BudgetDatabase.OpenInMemory();
        var store = StoreFixture.NewStore(staging);
        store.SaveCountry("TR");
        store.AddItem(StoreFixture.Monthly("Rent", Domain.Tracking.ItemKind.Expense, StoreFixture.TL(100)));

        staging.CopyTo(DbPath);

        using var reopened = BudgetDatabase.OpenFile(DbPath);
        var copy = StoreFixture.NewStore(reopened);
        Assert.Equal("TR", copy.Country);
        Assert.Single(copy.LoadItems());
        Assert.Equal(staging.DeviceId, reopened.DeviceId);
        Assert.Equal(2, StoreFixture.Log(reopened).Count);
    }
}
