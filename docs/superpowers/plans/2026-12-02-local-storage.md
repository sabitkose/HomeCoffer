# Local Storage (SQLite) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Persist items, groups, period settings and realizations of the payment tracking screen in a local SQLite database, with every write also appended to a change log.

**Architecture:** `HomeCoffer.Data` gets `BudgetDatabase` (connection, pragmas, migrations, device id) and `BudgetStore` (typed reads and transactional writes; each write appends one `change_log` row first, then changes state, in one transaction). The domain gains two small, storage-neutral additions (restore a `CellRecord`, read a `Schedule`'s parameters). The app swaps the in-memory `DemoBudget` for `BudgetStore` and seeds an empty database with the demo data.

**Tech Stack:** .NET 10, C# latest, `Microsoft.Data.Sqlite` 11 (already referenced), `System.Text.Json` (`Utf8JsonWriter` only), xunit v3 on Microsoft.Testing.Platform, Avalonia 12.

**Spec:** `docs/superpowers/specs/2026-12-02-local-storage-design.md`

## Global Constraints

- Everything in the repo is English: code, comments, commit messages, docs.
- No new package dependencies. Every dependency must be MIT-compatible and listed in `THIRD-PARTY-NOTICES.md` (SQLite ones already are).
- `TreatWarningsAsErrors` and `AnalysisLevel=latest-recommended` are on: the build must be warning-free.
- `HomeCoffer.Domain` references nothing else and does no I/O.
- Amounts are stored as invariant-culture decimal text, never floating point. Months `YYYY-MM`, dates `YYYY-MM-DD`, timestamps ISO 8601 UTC (UTC, `"Z"` suffix), ids GUID `"D"` strings, enums by name.
- Every store write runs in one transaction: one `change_log` row plus the state change, or nothing.
- Commits: imperative English subject, no type prefix (repo style, e.g. "Add recurrence schedules for items"), ending with the line `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Test names are sentences with underscores (`Undo_removes_the_record_and_its_entries`).
- Run all tests: `dotnet test --solution HomeCoffer.slnx`. One project: `dotnet test --project tests/HomeCoffer.Data.Tests`.

## Deviations from the spec (decided while planning)

- The groups table is named `item_groups`: `GROUPS` is an SQL keyword in SQLite's window-function syntax.
- `Schedule` gets three read-only properties (`StartMonth`, `StartDate`, `OneTimeDueDate`) so storage can save it; without them the schedule's start cannot be read.
- The demo seeder is `DemoData.Seed(BudgetStore, DateOnly)` (a static class replacing `DemoBudget`), not `DemoBudget.SeedInto`.

## File Map

| File | Change | Responsibility |
|---|---|---|
| `src/HomeCoffer.Domain/Tracking/CellRecord.cs` | modify | add `Restore` factory |
| `src/HomeCoffer.Domain/Scheduling/Schedule.cs` | modify | expose start month / start date / one-time due date |
| `tests/HomeCoffer.Domain.Tests/Tracking/CellRecordTests.cs` | create | tests for `Restore` |
| `tests/HomeCoffer.Domain.Tests/Scheduling/ScheduleTests.cs` | modify | test for the new properties |
| `src/HomeCoffer.Data/HomeCoffer.Data.csproj` | modify | `InternalsVisibleTo` for tests |
| `src/HomeCoffer.Data/Migrations.cs` | create | schema scripts |
| `src/HomeCoffer.Data/BudgetDatabase.cs` | create | open file/in-memory, pragmas, migrate, device id, command helpers |
| `src/HomeCoffer.Data/Codec.cs` | create | text encodings of ids, months, dates, amounts, enums |
| `src/HomeCoffer.Data/ScheduleColumns.cs` | create | `Schedule` ⇄ table columns |
| `src/HomeCoffer.Data/Payload.cs` | create | JSON payloads for change-log rows |
| `src/HomeCoffer.Data/BudgetStore.cs` | create | settings, groups, items (Task 3) |
| `src/HomeCoffer.Data/BudgetStore.Records.cs` | create | cell records and entries (Task 4), `partial` |
| `tests/HomeCoffer.Data.Tests/*` | create | test project, fixture, tests |
| `HomeCoffer.slnx` | modify | add the test project |
| `src/HomeCoffer.App/Demo/DemoBudget.cs` → `DemoData.cs` | replace | seed an empty store |
| `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs` | modify | use `BudgetStore` |
| `src/HomeCoffer.App/ViewModels/CellDetailsViewModel.cs` | modify | use `BudgetStore` |
| `src/HomeCoffer.App/Views/MainWindow.axaml.cs` | modify | open database, seed, dispose |

---

### Task 1: Domain additions for storage

**Files:**
- Modify: `src/HomeCoffer.Domain/Tracking/CellRecord.cs`
- Modify: `src/HomeCoffer.Domain/Scheduling/Schedule.cs`
- Create: `tests/HomeCoffer.Domain.Tests/Tracking/CellRecordTests.cs`
- Modify: `tests/HomeCoffer.Domain.Tests/Scheduling/ScheduleTests.cs`

**Interfaces:**
- Produces:
  - `public static CellRecord CellRecord.Restore(ItemId itemId, Currency currency, BudgetMonth month, Money? plannedAtRealization, IEnumerable<SubEntry> subEntries)`
  - `public virtual BudgetMonth? Schedule.StartMonth` (one-time and month-based), `public virtual DateOnly? Schedule.StartDate` (weekly/biweekly), `public virtual DateOnly? Schedule.OneTimeDueDate` (one-time)

- [ ] **Step 1: Write the failing tests**

Create `tests/HomeCoffer.Domain.Tests/Tracking/CellRecordTests.cs`:

```csharp
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public class CellRecordTests
{
    [Fact]
    public void Restored_record_keeps_its_frozen_plan_and_its_entries_in_order()
    {
        var itemId = ItemId.New();

        var record = CellRecord.Restore(itemId, Try, M(2026, 6), TL(15000),
            [new SubEntry(TL(100), D(2026, 6, 2)), new SubEntry(TL(50), D(2026, 6, 1))]);

        Assert.Equal(itemId, record.ItemId);
        Assert.Equal(M(2026, 6), record.Month);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(new[] { TL(100), TL(50) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal(TL(150), record.Actual);
    }

    [Fact]
    public void Restored_unplanned_record_has_no_plan()
    {
        var record = CellRecord.Restore(ItemId.New(), Try, M(2026, 6), null, [new SubEntry(TL(100), D(2026, 6, 2))]);

        Assert.Null(record.PlannedAtRealization);
    }

    [Fact]
    public void Restoring_without_entries_is_refused() =>
        Assert.Throws<ArgumentException>(() => CellRecord.Restore(ItemId.New(), Try, M(2026, 6), null, []));

    [Fact]
    public void Restoring_with_a_plan_in_another_currency_is_refused() =>
        Assert.Throws<ArgumentException>(() => CellRecord.Restore(ItemId.New(), Try, M(2026, 6), Dollars(10),
            [new SubEntry(TL(100), D(2026, 6, 2))]));
}
```

Append to the `ScheduleTests` class in `tests/HomeCoffer.Domain.Tests/Scheduling/ScheduleTests.cs` (add `using HomeCoffer.Domain.Periods;` and `using HomeCoffer.Domain.Scheduling;` at the top if they are missing):

```csharp
    [Fact]
    public void Schedule_exposes_the_parameters_needed_to_rebuild_it()
    {
        var oneTime = Schedule.OneTime(new BudgetMonth(2026, 9), new DateOnly(2026, 9, 14));
        Assert.Equal(new BudgetMonth(2026, 9), oneTime.StartMonth);
        Assert.Equal(new DateOnly(2026, 9, 14), oneTime.OneTimeDueDate);
        Assert.Null(oneTime.StartDate);

        var quarterly = Schedule.MonthBased(Frequency.Quarterly, new BudgetMonth(2026, 2), 15, ScheduleEnd.Never);
        Assert.Equal(new BudgetMonth(2026, 2), quarterly.StartMonth);
        Assert.Null(quarterly.StartDate);
        Assert.Null(quarterly.OneTimeDueDate);

        var weekly = Schedule.DayBased(Frequency.Weekly, new DateOnly(2026, 1, 5), ScheduleEnd.Never);
        Assert.Equal(new DateOnly(2026, 1, 5), weekly.StartDate);
        Assert.Null(weekly.StartMonth);
        Assert.Null(weekly.OneTimeDueDate);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS with `CS0117: 'CellRecord' does not contain a definition for 'Restore'` and `'Schedule' does not contain a definition for 'StartMonth'`.

- [ ] **Step 3: Implement `CellRecord.Restore`**

In `src/HomeCoffer.Domain/Tracking/CellRecord.cs` replace the private constructor:

```csharp
    private CellRecord(ItemId itemId, Currency currency, BudgetMonth month, Money? plannedAtRealization)
    {
        ItemId = itemId;
        Currency = currency;
        Month = month;
        PlannedAtRealization = plannedAtRealization;
    }
```

In `WithSubEntry`, change the construction line to:

```csharp
        var record = new CellRecord(item.Id, item.Currency, month, CellEvaluator.CurrentPlan(item, month, calendar).Planned);
```

Add after `WithSubEntry`:

```csharp
    /// <summary>
    /// Rebuilds a stored record exactly as it was realized. The plan is not recomputed: it is the one frozen
    /// at realization, even if the item's plan has changed since.
    /// </summary>
    public static CellRecord Restore(ItemId itemId, Currency currency, BudgetMonth month, Money? plannedAtRealization,
        IEnumerable<SubEntry> subEntries)
    {
        ArgumentNullException.ThrowIfNull(subEntries);
        if (plannedAtRealization is { } plan && plan.Currency != currency)
        {
            throw new ArgumentException($"The plan must be in {currency}.", nameof(plannedAtRealization));
        }

        var record = new CellRecord(itemId, currency, month, plannedAtRealization);
        foreach (var entry in subEntries)
        {
            record.AddSubEntry(entry);
        }

        return record._subEntries.Count > 0
            ? record
            : throw new ArgumentException("A realized cell has at least one entry.", nameof(subEntries));
    }
```

- [ ] **Step 4: Implement the `Schedule` properties**

In `src/HomeCoffer.Domain/Scheduling/Schedule.cs`, after `public virtual int? DueDayOfMonth => null;` add:

```csharp
    /// <summary>The month of a one-time item, or the first month of a month-based item.</summary>
    public virtual BudgetMonth? StartMonth => null;

    /// <summary>The first date of a weekly or biweekly item.</summary>
    public virtual DateOnly? StartDate => null;

    /// <summary>The due date of a one-time item, if it has one.</summary>
    public virtual DateOnly? OneTimeDueDate => null;
```

Inside `OneTimeSchedule` (before `Generate`) add:

```csharp
        public override BudgetMonth? StartMonth => Month;

        public override DateOnly? OneTimeDueDate => DueDate;
```

Inside `MonthBasedSchedule`, next to the `DueDayOfMonth` override, add:

```csharp
        public override BudgetMonth? StartMonth => Start;
```

Inside `DayBasedSchedule` (before `Generate`) add:

```csharp
        public override DateOnly? StartDate => Start;
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS, 81 tests (76 existing + 5 new).

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.Domain tests/HomeCoffer.Domain.Tests
git commit -m "Let storage restore realized cells and read schedules

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Database, schema and device id

**Files:**
- Modify: `src/HomeCoffer.Data/HomeCoffer.Data.csproj`
- Create: `src/HomeCoffer.Data/Migrations.cs`
- Create: `src/HomeCoffer.Data/BudgetDatabase.cs`
- Create: `tests/HomeCoffer.Data.Tests/HomeCoffer.Data.Tests.csproj`
- Create: `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs`
- Modify: `HomeCoffer.slnx`

**Interfaces:**
- Produces:
  - `public sealed class BudgetDatabase : IDisposable`
    - `public static BudgetDatabase OpenFile(string path)`, `public static BudgetDatabase OpenInMemory()`
    - `public static string DefaultPath { get; }`, `public static int LatestVersion { get; }`
    - `public Guid DeviceId { get; }`
    - `internal SqliteConnection Connection { get; }`
    - `internal SqliteCommand Command(string sql, SqliteTransaction? transaction = null)`
    - `internal void Execute(string sql, SqliteTransaction? transaction = null)`
    - `internal object? Scalar(string sql, SqliteTransaction? transaction = null)`
  - Tables: `device`, `settings`, `item_groups`, `items`, `cell_records`, `sub_entries`, `change_log` (columns below).

- [ ] **Step 1: Create the test project**

`tests/HomeCoffer.Data.Tests/HomeCoffer.Data.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <IsPackable>false</IsPackable>
    <!-- Test method names describe behaviour in sentences (Underscore_separated). -->
    <NoWarn>$(NoWarn);CA1707</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="xunit.v3" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\HomeCoffer.Data\HomeCoffer.Data.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
</Project>
```

In `HomeCoffer.slnx`, inside `<Folder Name="/tests/">`, add before the Domain tests line:

```xml
    <Project Path="tests/HomeCoffer.Data.Tests/HomeCoffer.Data.Tests.csproj" />
```

In `src/HomeCoffer.Data/HomeCoffer.Data.csproj` add:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="HomeCoffer.Data.Tests" />
  </ItemGroup>
```

- [ ] **Step 2: Write the failing tests**

`tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs`:

```csharp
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

        Assert.Equal(1, BudgetDatabase.LatestVersion);
        Assert.Equal(1L, database.Scalar("PRAGMA user_version;"));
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
        using (BudgetDatabase.OpenFile(DbPath))
        {
        }

        var newer = BudgetDatabase.LatestVersion + 1;
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {newer};");
            command.ExecuteNonQuery();
        }

        var error = Assert.Throws<InvalidOperationException>(() => BudgetDatabase.OpenFile(DbPath));

        Assert.Contains("newer", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_path_is_in_the_local_application_data_folder()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeCoffer", "homecoffer.db");

        Assert.Equal(expected, BudgetDatabase.DefaultPath);
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAILS with `CS0246: The type or namespace name 'BudgetDatabase' could not be found`.

- [ ] **Step 4: Write the schema**

`src/HomeCoffer.Data/Migrations.cs`:

```csharp
namespace HomeCoffer.Data;

/// <summary>
/// Schema scripts in order: script N (1-based) brings a database to <c>user_version</c> N.
/// Never edit a released script; add a new one.
/// </summary>
internal static class Migrations
{
    public static readonly IReadOnlyList<string> Scripts =
    [
        """
        CREATE TABLE device (
            id TEXT PRIMARY KEY NOT NULL);

        CREATE TABLE settings (
            key TEXT PRIMARY KEY NOT NULL,
            value TEXT NOT NULL);

        CREATE TABLE item_groups (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            currency TEXT NOT NULL,
            parent_id TEXT NULL REFERENCES item_groups (id),
            sort_order INTEGER NOT NULL);

        CREATE TABLE items (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            currency TEXT NOT NULL,
            planned_amount TEXT NULL,
            group_id TEXT NULL REFERENCES item_groups (id),
            sort_order INTEGER NOT NULL,
            frequency TEXT NOT NULL,
            start_month TEXT NULL,
            start_date TEXT NULL,
            due_day INTEGER NULL,
            due_date TEXT NULL,
            end_kind TEXT NOT NULL,
            end_date TEXT NULL,
            end_count INTEGER NULL);

        CREATE TABLE cell_records (
            item_id TEXT NOT NULL REFERENCES items (id),
            month TEXT NOT NULL,
            planned_at_realization TEXT NULL,
            PRIMARY KEY (item_id, month));

        CREATE TABLE sub_entries (
            id TEXT PRIMARY KEY NOT NULL,
            item_id TEXT NOT NULL,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            date TEXT NOT NULL,
            seq INTEGER NOT NULL,
            FOREIGN KEY (item_id, month) REFERENCES cell_records (item_id, month) ON DELETE CASCADE);

        CREATE INDEX sub_entries_by_cell ON sub_entries (item_id, month, seq);

        CREATE TABLE change_log (
            id TEXT PRIMARY KEY NOT NULL,
            device_id TEXT NOT NULL,
            at_utc TEXT NOT NULL,
            kind TEXT NOT NULL,
            payload TEXT NOT NULL);
        """,
    ];
}
```

- [ ] **Step 5: Write `BudgetDatabase`**

`src/HomeCoffer.Data/BudgetDatabase.cs`:

```csharp
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// An open HomeCoffer database: one SQLite connection with foreign keys on, its schema brought up to date when
/// opened. A database written by a newer app version is refused rather than changed.
/// </summary>
public sealed class BudgetDatabase : IDisposable
{
    private BudgetDatabase(SqliteConnection connection, bool writeAheadLog)
    {
        Connection = connection;
        try
        {
            Execute("PRAGMA foreign_keys = ON;");
            if (writeAheadLog)
            {
                Execute("PRAGMA journal_mode = WAL;");
            }

            Migrate();
            DeviceId = LoadOrCreateDeviceId();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>The schema version this app writes.</summary>
    public static int LatestVersion => Migrations.Scripts.Count;

    /// <summary>The database file in the OS application data folder.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeCoffer", "homecoffer.db");

    /// <summary>This device's id, made once when the database was created.</summary>
    public Guid DeviceId { get; }

    internal SqliteConnection Connection { get; }

    /// <summary>Opens or creates the database file, creating its folder if needed.</summary>
    public static BudgetDatabase OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var builder = new SqliteConnectionStringBuilder { DataSource = fullPath, Pooling = false };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return new BudgetDatabase(connection, writeAheadLog: true);
    }

    /// <summary>A private in-memory database that lives until disposed (tests).</summary>
    public static BudgetDatabase OpenInMemory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return new BudgetDatabase(connection, writeAheadLog: false);
    }

    public void Dispose() => Connection.Dispose();

    internal SqliteCommand Command(string sql, SqliteTransaction? transaction = null)
    {
        var command = Connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    internal void Execute(string sql, SqliteTransaction? transaction = null)
    {
        using var command = Command(sql, transaction);
        command.ExecuteNonQuery();
    }

    internal object? Scalar(string sql, SqliteTransaction? transaction = null)
    {
        using var command = Command(sql, transaction);
        return command.ExecuteScalar();
    }

    private void Migrate()
    {
        var version = Convert.ToInt32(Scalar("PRAGMA user_version;"), CultureInfo.InvariantCulture);
        if (version > LatestVersion)
        {
            throw new InvalidOperationException(
                $"The database is at schema version {version}, newer than this app supports ({LatestVersion}). Update HomeCoffer.");
        }

        if (version == LatestVersion)
        {
            return;
        }

        using var transaction = Connection.BeginTransaction();
        for (var next = version + 1; next <= LatestVersion; next++)
        {
            Execute(Migrations.Scripts[next - 1], transaction);
            Execute(string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {next};"), transaction);
        }

        transaction.Commit();
    }

    private Guid LoadOrCreateDeviceId()
    {
        if (Scalar("SELECT id FROM device LIMIT 1;") is string existing)
        {
            return Guid.Parse(existing);
        }

        var id = Guid.NewGuid();
        using var command = Command("INSERT INTO device (id) VALUES ($id);");
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.ExecuteNonQuery();
        return id;
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS, 5 tests. If the WAL pragma leaves `-wal`/`-shm` files that block folder deletion on Windows CI, they are released by `Dispose` because pooling is off; no change needed unless CI fails.

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests HomeCoffer.slnx
git commit -m "Open the local database and create its schema

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Store settings, groups and items with a change log

**Files:**
- Create: `src/HomeCoffer.Data/Codec.cs`
- Create: `src/HomeCoffer.Data/ScheduleColumns.cs`
- Create: `src/HomeCoffer.Data/Payload.cs`
- Create: `src/HomeCoffer.Data/BudgetStore.cs`
- Create: `tests/HomeCoffer.Data.Tests/StoreFixture.cs`
- Create: `tests/HomeCoffer.Data.Tests/ItemStorageTests.cs`

**Interfaces:**
- Consumes: `BudgetDatabase` (Task 2); `Schedule.StartMonth/StartDate/OneTimeDueDate` (Task 1).
- Produces (`public sealed partial class BudgetStore`, namespace `HomeCoffer.Data`):
  - `public BudgetStore(BudgetDatabase database, TimeProvider time)`
  - `public PeriodCalendar Calendar { get; }` (from stored settings; default settings when none)
  - `public bool IsEmpty { get; }` (no items)
  - `public PeriodSettings LoadPeriodSettings()`, `public void SavePeriodSettings(PeriodSettings settings)`
  - `public void AddGroup(Group group)`, `public IReadOnlyList<Group> LoadGroups()` (insertion order)
  - `public void AddItem(Item item)`, `public IReadOnlyList<Item> LoadItems()` (insertion order), `public Item LoadItem(ItemId id)` (throws `KeyNotFoundException`)
  - private `void Write(string kind, string payload, Action<SqliteTransaction> apply)` and helpers `Add`, `Text`, `Int` used by Task 4
  - Change-log kinds: `SettingsChanged`, `GroupAdded`, `ItemAdded`
  - Internal helpers: `Codec`, `ScheduleColumns`, `Payload`
- Test helpers (`StoreFixture`): `Try`, `Usd`, `TL(decimal)`, `Dollars(decimal)`, `M(int,int)`, `D(int,int,int)`, `Now`, `NewStore(BudgetDatabase)`, `Log(BudgetDatabase)`, `Monthly(...)`

- [ ] **Step 1: Write the test fixture**

`tests/HomeCoffer.Data.Tests/StoreFixture.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Data.Tests;

/// <summary>Fictional family data, a fixed clock and a reader for the change log.</summary>
internal static class StoreFixture
{
    public static readonly Currency Try = Currency.Parse("TRY");
    public static readonly Currency Usd = Currency.Parse("USD");
    public static readonly DateTimeOffset Now = new(2026, 6, 10, 9, 30, 0, TimeSpan.Zero);

    public static Money TL(decimal amount) => new(amount, Try);

    public static Money Dollars(decimal amount) => new(amount, Usd);

    public static BudgetMonth M(int y, int m) => new(y, m);

    public static DateOnly D(int y, int m, int d) => new(y, m, d);

    public static BudgetStore NewStore(BudgetDatabase database) => new(database, new FixedTime(Now));

    public static Item Monthly(string name, ItemKind kind, Money planned, int? dueDay = null, GroupId? group = null) =>
        new(ItemId.New(), name, kind, planned.Currency, planned,
            Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay, ScheduleEnd.Never)) { Group = group };

    public static List<LogRow> Log(BudgetDatabase database)
    {
        using var command = database.Command("SELECT kind, device_id, at_utc, payload FROM change_log ORDER BY rowid;");
        using var reader = command.ExecuteReader();
        var rows = new List<LogRow>();
        while (reader.Read())
        {
            rows.Add(new LogRow(reader.GetString(0), Guid.Parse(reader.GetString(1)), reader.GetString(2), reader.GetString(3)));
        }

        return rows;
    }

    public sealed record LogRow(string Kind, Guid DeviceId, string AtUtc, string Payload);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
```

- [ ] **Step 2: Write the failing tests**

`tests/HomeCoffer.Data.Tests/ItemStorageTests.cs`:

```csharp
using System.Text.Json;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ItemStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public ItemStorageTests() => _store = NewStore(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Items_round_trip_with_every_schedule_shape_and_end_rule()
    {
        Schedule[] schedules =
        [
            Schedule.OneTime(M(2026, 9)),
            Schedule.OneTime(M(2026, 9), D(2026, 9, 14)),
            Schedule.MonthBased(Frequency.Monthly, M(2025, 1), 5, ScheduleEnd.Never),
            Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never),
            Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 31, ScheduleEnd.OnDate(D(2027, 12, 31))),
            Schedule.MonthBased(Frequency.SemiAnnual, M(2026, 3), 1, ScheduleEnd.AfterOccurrences(4)),
            Schedule.MonthBased(Frequency.Yearly, M(2026, 4), 15, ScheduleEnd.Never),
            Schedule.DayBased(Frequency.Weekly, D(2026, 1, 5), ScheduleEnd.Never),
            Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 9), ScheduleEnd.AfterOccurrences(10)),
        ];
        var items = schedules
            .Select((s, i) => new Item(ItemId.New(), $"Item {i}", ItemKind.Expense, Try, TL(100.25m + i), s))
            .ToArray();

        foreach (var item in items)
        {
            _store.AddItem(item);
        }

        Assert.Equal(items, _store.LoadItems());
    }

    [Fact]
    public void Item_without_a_planned_amount_and_in_another_currency_round_trips()
    {
        var repairs = new Item(ItemId.New(), "Repairs", ItemKind.Expense, Usd, null, Schedule.OneTime(M(2026, 5)));

        _store.AddItem(repairs);

        Assert.Equal(repairs, _store.LoadItem(repairs.Id));
    }

    [Fact]
    public void Loading_an_unknown_item_fails() =>
        Assert.Throws<KeyNotFoundException>(() => _store.LoadItem(ItemId.New()));

    [Fact]
    public void Groups_round_trip_with_parents_and_items_keep_their_group_and_order()
    {
        var home = new Group(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null);
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: home.Id);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), 20, bills.Id);

        _store.AddGroup(home);
        _store.AddGroup(bills);
        _store.AddItem(water);
        _store.AddItem(electricity);

        Assert.Equal(new[] { home, bills }, _store.LoadGroups());
        Assert.Equal(new[] { water, electricity }, _store.LoadItems());
    }

    [Fact]
    public void Store_is_empty_until_an_item_is_added()
    {
        Assert.True(_store.IsEmpty);

        _store.AddItem(Monthly("Rent", ItemKind.Expense, TL(15000)));

        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void Period_settings_default_until_saved_and_then_drive_the_calendar()
    {
        Assert.Equal(PeriodSettings.Default, _store.LoadPeriodSettings());

        _store.SavePeriodSettings(new PeriodSettings(25, 4));

        Assert.Equal(new PeriodSettings(25, 4), _store.LoadPeriodSettings());
        Assert.Equal(new PeriodSettings(25, 4), _store.Calendar.Settings);
        Assert.Equal(new PeriodSettings(25, 4), NewStore(_database).Calendar.Settings);
    }

    [Fact]
    public void Every_write_appends_one_change_log_row_from_this_device()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);

        _store.SavePeriodSettings(new PeriodSettings(1, 1));
        _store.AddGroup(bills);
        _store.AddItem(water);

        var log = Log(_database);
        Assert.Equal(new[] { "SettingsChanged", "GroupAdded", "ItemAdded" }, log.Select(r => r.Kind));
        Assert.All(log, r => Assert.Equal(_database.DeviceId, r.DeviceId));
        Assert.All(log, r => Assert.Equal(Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture), r.AtUtc));

        using var payload = JsonDocument.Parse(log[2].Payload);
        Assert.Equal(water.Id.Value.ToString("D"), payload.RootElement.GetProperty("id").GetString());
        Assert.Equal("Water", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("500", payload.RootElement.GetProperty("plannedAmount").GetString());
        Assert.Equal("Monthly", payload.RootElement.GetProperty("schedule").GetProperty("frequency").GetString());
    }

    [Fact]
    public void A_failed_write_changes_neither_the_data_nor_the_log()
    {
        var orphan = Monthly("Water", ItemKind.Expense, TL(500), group: GroupId.New());

        Assert.Throws<SqliteException>(() => _store.AddItem(orphan));

        Assert.Empty(_store.LoadItems());
        Assert.Empty(Log(_database));
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAILS with `CS0246: The type or namespace name 'BudgetStore' could not be found`.

- [ ] **Step 4: Write the encoders**

`src/HomeCoffer.Data/Codec.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Data;

/// <summary>Text encodings used in the database and in change-log payloads. Culture-independent.</summary>
internal static class Codec
{
    public static string Id(Guid id) => id.ToString("D");

    public static string Month(BudgetMonth month) =>
        string.Create(CultureInfo.InvariantCulture, $"{month.Year:D4}-{month.Month:D2}");

    public static BudgetMonth ParseMonth(string text) =>
        text.Length == 7 && text[4] == '-'
            ? new BudgetMonth(int.Parse(text[..4], CultureInfo.InvariantCulture), int.Parse(text[5..], CultureInfo.InvariantCulture))
            : throw new InvalidDataException($"'{text}' is not a YYYY-MM month.");

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Amount(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    public static decimal ParseAmount(string text) => decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);

    public static string Timestamp(DateTimeOffset time) => time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    /// <summary>Parses an enum by its exact name; numbers and unknown names are refused.</summary>
    public static T ParseEnum<T>(string text)
        where T : struct, Enum =>
        Enum.GetNames<T>().Contains(text, StringComparer.Ordinal)
            ? Enum.Parse<T>(text)
            : throw new InvalidDataException($"'{text}' is not a known {typeof(T).Name}.");
}
```

`src/HomeCoffer.Data/ScheduleColumns.cs`:

```csharp
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Data;

/// <summary>A schedule as the <c>items</c> table stores it, one value per column.</summary>
internal sealed record ScheduleColumns(
    string Frequency,
    string? StartMonth,
    string? StartDate,
    int? DueDay,
    string? DueDate,
    string EndKind,
    string? EndDate,
    int? EndCount)
{
    public static ScheduleColumns From(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return new ScheduleColumns(
            schedule.Frequency.ToString(),
            schedule.StartMonth is { } month ? Codec.Month(month) : null,
            schedule.StartDate is { } start ? Codec.Date(start) : null,
            schedule.DueDayOfMonth,
            schedule.OneTimeDueDate is { } due ? Codec.Date(due) : null,
            schedule.End switch
            {
                ScheduleEnd.EndsOnDate => "OnDate",
                ScheduleEnd.EndsAfterOccurrences => "AfterOccurrences",
                _ => "Never",
            },
            schedule.End is ScheduleEnd.EndsOnDate onDate ? Codec.Date(onDate.LastDay) : null,
            schedule.End is ScheduleEnd.EndsAfterOccurrences after ? after.Count : null);
    }

    public Schedule ToSchedule()
    {
        var end = EndKind switch
        {
            "Never" => ScheduleEnd.Never,
            "OnDate" => ScheduleEnd.OnDate(Codec.ParseDate(Required(EndDate, "end_date"))),
            "AfterOccurrences" => ScheduleEnd.AfterOccurrences(EndCount ?? throw Missing("end_count")),
            _ => throw new InvalidDataException($"'{EndKind}' is not a known schedule end."),
        };
        var frequency = Codec.ParseEnum<Frequency>(Frequency);
        return frequency switch
        {
            Domain.Scheduling.Frequency.OneTime => Schedule.OneTime(
                Codec.ParseMonth(Required(StartMonth, "start_month")),
                DueDate is null ? null : Codec.ParseDate(DueDate)),
            Domain.Scheduling.Frequency.Weekly or Domain.Scheduling.Frequency.Biweekly => Schedule.DayBased(
                frequency, Codec.ParseDate(Required(StartDate, "start_date")), end),
            _ => Schedule.MonthBased(frequency, Codec.ParseMonth(Required(StartMonth, "start_month")), DueDay, end),
        };
    }

    private static string Required(string? value, string column) => value ?? throw Missing(column);

    private static InvalidDataException Missing(string column) => new($"Stored schedule has no {column}.");
}
```

`src/HomeCoffer.Data/Payload.cs`:

```csharp
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace HomeCoffer.Data;

/// <summary>Builds the JSON object stored in a change-log row. Uses the writer directly (no reflection).</summary>
internal static class Payload
{
    public static string Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static void WriteSchedule(Utf8JsonWriter writer, ScheduleColumns schedule)
    {
        writer.WriteStartObject("schedule");
        writer.WriteString("frequency", schedule.Frequency);
        writer.WriteString("startMonth", schedule.StartMonth);
        writer.WriteString("startDate", schedule.StartDate);
        WriteNumberOrNull(writer, "dueDay", schedule.DueDay);
        writer.WriteString("dueDate", schedule.DueDate);
        writer.WriteString("endKind", schedule.EndKind);
        writer.WriteString("endDate", schedule.EndDate);
        WriteNumberOrNull(writer, "endCount", schedule.EndCount);
        writer.WriteEndObject();
    }

    private static void WriteNumberOrNull(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
```

(`Utf8JsonWriter.WriteString(name, (string?)null)` writes a JSON `null`.)

- [ ] **Step 5: Write `BudgetStore` (settings, groups, items)**

`src/HomeCoffer.Data/BudgetStore.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// Reads and writes the family budget in the local database. Every write runs in one transaction that appends
/// one change-log row (for future sync) and changes the current-state tables, or does neither.
/// </summary>
public sealed partial class BudgetStore
{
    private const string ItemColumns =
        "id, name, kind, currency, planned_amount, group_id, frequency, start_month, start_date, due_day, due_date, end_kind, end_date, end_count";

    private readonly BudgetDatabase _database;
    private readonly TimeProvider _time;

    public BudgetStore(BudgetDatabase database, TimeProvider time)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Calendar = new PeriodCalendar(LoadPeriodSettings());
    }

    /// <summary>The budget period calendar of the stored settings.</summary>
    public PeriodCalendar Calendar { get; private set; }

    /// <summary>True while no item has been stored (a new installation).</summary>
    public bool IsEmpty => Convert.ToInt64(_database.Scalar("SELECT COUNT(*) FROM items;"), CultureInfo.InvariantCulture) == 0;

    public PeriodSettings LoadPeriodSettings()
    {
        using var command = _database.Command("SELECT key, value FROM settings;");
        using var reader = command.ExecuteReader();
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        while (reader.Read())
        {
            values[reader.GetString(0)] = int.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
        }

        return new PeriodSettings(
            values.GetValueOrDefault("month_start_day", PeriodSettings.Default.MonthStartDay),
            values.GetValueOrDefault("year_start_month", PeriodSettings.Default.YearStartMonth));
    }

    public void SavePeriodSettings(PeriodSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var payload = Payload.Write(w =>
        {
            w.WriteNumber("monthStartDay", settings.MonthStartDay);
            w.WriteNumber("yearStartMonth", settings.YearStartMonth);
        });
        Write("SettingsChanged", payload, transaction =>
        {
            SaveSetting(transaction, "month_start_day", settings.MonthStartDay);
            SaveSetting(transaction, "year_start_month", settings.YearStartMonth);
        });
        Calendar = new PeriodCalendar(settings);
    }

    public void AddGroup(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var parent = group.Parent is { } p ? Codec.Id(p.Value) : null;
        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(group.Id.Value));
            w.WriteString("name", group.Name);
            w.WriteString("kind", group.Kind.ToString());
            w.WriteString("currency", group.Currency.Code);
            w.WriteString("parentId", parent);
        });
        Write("GroupAdded", payload, transaction =>
        {
            using var command = _database.Command(
                """
                INSERT INTO item_groups (id, name, kind, currency, parent_id, sort_order)
                VALUES ($id, $name, $kind, $currency, $parent, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM item_groups));
                """, transaction);
            Add(command, "$id", Codec.Id(group.Id.Value));
            Add(command, "$name", group.Name);
            Add(command, "$kind", group.Kind.ToString());
            Add(command, "$currency", group.Currency.Code);
            Add(command, "$parent", parent);
            command.ExecuteNonQuery();
        });
    }

    public IReadOnlyList<Group> LoadGroups()
    {
        using var command = _database.Command("SELECT id, name, kind, currency, parent_id FROM item_groups ORDER BY sort_order;");
        using var reader = command.ExecuteReader();
        var groups = new List<Group>();
        while (reader.Read())
        {
            groups.Add(new Group(
                new GroupId(Guid.Parse(reader.GetString(0))),
                reader.GetString(1),
                Codec.ParseEnum<ItemKind>(reader.GetString(2)),
                Currency.Parse(reader.GetString(3)),
                Text(reader, 4) is { } parent ? new GroupId(Guid.Parse(parent)) : null));
        }

        return groups;
    }

    public void AddItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var schedule = ScheduleColumns.From(item.Schedule);
        var planned = item.PlannedAmount is { } amount ? Codec.Amount(amount.Amount) : null;
        var group = item.Group is { } g ? Codec.Id(g.Value) : null;
        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(item.Id.Value));
            w.WriteString("name", item.Name);
            w.WriteString("kind", item.Kind.ToString());
            w.WriteString("currency", item.Currency.Code);
            w.WriteString("plannedAmount", planned);
            w.WriteString("groupId", group);
            Payload.WriteSchedule(w, schedule);
        });
        Write("ItemAdded", payload, transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO items ({ItemColumns}, sort_order)
                VALUES ($id, $name, $kind, $currency, $planned, $group, $frequency, $startMonth, $startDate, $dueDay,
                        $dueDate, $endKind, $endDate, $endCount, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items));
                """, transaction);
            Add(command, "$id", Codec.Id(item.Id.Value));
            Add(command, "$name", item.Name);
            Add(command, "$kind", item.Kind.ToString());
            Add(command, "$currency", item.Currency.Code);
            Add(command, "$planned", planned);
            Add(command, "$group", group);
            Add(command, "$frequency", schedule.Frequency);
            Add(command, "$startMonth", schedule.StartMonth);
            Add(command, "$startDate", schedule.StartDate);
            Add(command, "$dueDay", schedule.DueDay);
            Add(command, "$dueDate", schedule.DueDate);
            Add(command, "$endKind", schedule.EndKind);
            Add(command, "$endDate", schedule.EndDate);
            Add(command, "$endCount", schedule.EndCount);
            command.ExecuteNonQuery();
        });
    }

    public IReadOnlyList<Item> LoadItems()
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items ORDER BY sort_order;");
        return ReadItems(command);
    }

    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    public Item LoadItem(ItemId id)
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items WHERE id = $id;");
        Add(command, "$id", Codec.Id(id.Value));
        return ReadItems(command).SingleOrDefault() ?? throw new KeyNotFoundException($"No item with id {id.Value}.");
    }

    private static List<Item> ReadItems(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var items = new List<Item>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(3));
            var schedule = new ScheduleColumns(reader.GetString(6), Text(reader, 7), Text(reader, 8), Int(reader, 9),
                Text(reader, 10), reader.GetString(11), Text(reader, 12), Int(reader, 13)).ToSchedule();
            items.Add(new Item(
                new ItemId(Guid.Parse(reader.GetString(0))),
                reader.GetString(1),
                Codec.ParseEnum<ItemKind>(reader.GetString(2)),
                currency,
                Text(reader, 4) is { } planned ? new Money(Codec.ParseAmount(planned), currency) : null,
                schedule)
            {
                Group = Text(reader, 5) is { } group ? new GroupId(Guid.Parse(group)) : null,
            });
        }

        return items;
    }

    private void SaveSetting(SqliteTransaction transaction, string key, int value)
    {
        using var command = _database.Command(
            "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
            transaction);
        Add(command, "$key", key);
        Add(command, "$value", value.ToString(CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Runs one write: appends the change-log row first, then applies the state change, in one transaction.
    /// Any exception rolls both back.
    /// </summary>
    private void Write(string kind, string payload, Action<SqliteTransaction> apply)
    {
        using var transaction = _database.Connection.BeginTransaction();
        using (var log = _database.Command(
            "INSERT INTO change_log (id, device_id, at_utc, kind, payload) VALUES ($id, $device, $at, $kind, $payload);",
            transaction))
        {
            Add(log, "$id", Codec.Id(Guid.NewGuid()));
            Add(log, "$device", Codec.Id(_database.DeviceId));
            Add(log, "$at", Codec.Timestamp(_time.GetUtcNow()));
            Add(log, "$kind", kind);
            Add(log, "$payload", payload);
            log.ExecuteNonQuery();
        }

        apply(transaction);
        transaction.Commit();
    }

    private static void Add(SqliteCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    private static int? Int(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);
}
```

Note on the conditional expressions `... is { } x ? new Money(...) : null` and `... ? new GroupId(...) : null`: C# 9+ target-types them to `Money?` / `GroupId?`; if the compiler reports CS0173, cast the `null` (`(Money?)null`, `(GroupId?)null`).

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS, 13 tests (5 + 8).

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Store settings, groups and items with a change log

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Store realizations and entries

**Files:**
- Create: `src/HomeCoffer.Data/BudgetStore.Records.cs`
- Create: `tests/HomeCoffer.Data.Tests/RecordStorageTests.cs`

**Interfaces:**
- Consumes: `BudgetStore` internals from Task 3 (`Write`, `Add`, `Text`, `LoadItem`, `Calendar`, `_database`); `CellRecord.Restore` (Task 1).
- Produces:
  - `public IReadOnlyList<CellRecord> LoadRecords(BudgetYear year)`
  - `public CellRecord? RecordOf(ItemId item, BudgetMonth month)`
  - `public void AddEntry(ItemId itemId, BudgetMonth month, Money amount, DateOnly date)` — the first entry realizes the cell and freezes the current plan; throws `ArgumentException` for a currency other than the item's, `KeyNotFoundException` for an unknown item.
  - `public void UndoRealization(ItemId itemId, BudgetMonth month)` — no-op (and no log row) when the cell is not realized.
  - Change-log kinds: `SubEntryAdded`, `RealizationUndone`

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Data.Tests/RecordStorageTests.cs`:

```csharp
using System.Text.Json;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class RecordStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Item _rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
    private readonly Item _market = Monthly("Groceries", ItemKind.Expense, TL(6000));

    public RecordStorageTests()
    {
        _store = NewStore(_database);
        _store.AddItem(_rent);
        _store.AddItem(_market);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void First_entry_realizes_the_cell_with_the_current_plan_frozen()
    {
        _store.AddEntry(_rent.Id, M(2026, 6), TL(15500), D(2026, 6, 5));

        var record = _store.RecordOf(_rent.Id, M(2026, 6));

        Assert.NotNull(record);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(TL(15500), record.Actual);
        Assert.Equal(D(2026, 6, 5), Assert.Single(record.SubEntries).Date);
    }

    [Fact]
    public void Entry_in_a_month_without_a_plan_is_unplanned()
    {
        var service = new Item(ItemId.New(), "Car service", ItemKind.Expense, Try, TL(8000), Schedule.OneTime(M(2026, 9)));
        _store.AddItem(service);

        _store.AddEntry(service.Id, M(2026, 3), TL(1200), D(2026, 3, 4));

        Assert.Null(_store.RecordOf(service.Id, M(2026, 3))!.PlannedAtRealization);
    }

    [Fact]
    public void Further_entries_join_the_cell_in_the_order_they_were_added()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 1));
        _store.AddEntry(_market.Id, M(2026, 6), TL(-150), D(2026, 6, 9));

        var record = _store.RecordOf(_market.Id, M(2026, 6))!;

        Assert.Equal(new[] { TL(2350), TL(1800), TL(-150) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal(TL(4000), record.Actual);
    }

    [Fact]
    public void Frozen_plan_survives_a_later_change_of_the_items_plan()
    {
        _store.AddEntry(_rent.Id, M(2026, 6), TL(15000), D(2026, 6, 5));

        _database.Execute($"UPDATE items SET planned_amount = '17000' WHERE id = '{_rent.Id.Value:D}';");

        Assert.Equal(TL(15000), _store.RecordOf(_rent.Id, M(2026, 6))!.PlannedAtRealization);
        Assert.Equal(TL(17000), _store.LoadItem(_rent.Id).PlannedAmount);
    }

    [Fact]
    public void Amounts_keep_every_decimal_digit()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(1234.5678m), D(2026, 6, 3));

        Assert.Equal(TL(1234.5678m), _store.RecordOf(_market.Id, M(2026, 6))!.Actual);
    }

    [Fact]
    public void Records_of_a_year_are_only_those_in_its_months()
    {
        _store.AddEntry(_rent.Id, M(2025, 12), TL(15000), D(2025, 12, 5));
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));
        _store.AddEntry(_market.Id, M(2026, 12), TL(900), D(2026, 12, 2));
        _store.AddEntry(_rent.Id, M(2027, 1), TL(15000), D(2027, 1, 5));

        var records = _store.LoadRecords(new BudgetYear(2026, 1));

        Assert.Equal(
            new[] { (_rent.Id, M(2026, 1)), (_market.Id, M(2026, 12)) }.OrderBy(x => x.Item2),
            records.Select(r => (r.ItemId, r.Month)).OrderBy(x => x.Month));
    }

    [Fact]
    public void Undo_removes_the_record_and_its_entries()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 8));

        _store.UndoRealization(_market.Id, M(2026, 6));

        Assert.Null(_store.RecordOf(_market.Id, M(2026, 6)));
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM sub_entries;"));
        Assert.Equal("RealizationUndone", Log(_database)[^1].Kind);
    }

    [Fact]
    public void Undoing_a_cell_that_is_not_realized_does_nothing()
    {
        var before = Log(_database).Count;

        _store.UndoRealization(_rent.Id, M(2026, 6));

        Assert.Equal(before, Log(_database).Count);
    }

    [Fact]
    public void Entry_in_another_currency_is_refused_and_nothing_is_written()
    {
        var before = Log(_database).Count;

        Assert.Throws<ArgumentException>(() => _store.AddEntry(_rent.Id, M(2026, 6), Dollars(500), D(2026, 6, 5)));

        Assert.Null(_store.RecordOf(_rent.Id, M(2026, 6)));
        Assert.Equal(before, Log(_database).Count);
    }

    [Fact]
    public void Each_entry_is_logged_with_its_id_and_whether_it_realized_the_cell()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 8));

        var entries = Log(_database).Where(r => r.Kind == "SubEntryAdded").ToArray();
        Assert.Equal(2, entries.Length);
        using var first = JsonDocument.Parse(entries[0].Payload);
        using var second = JsonDocument.Parse(entries[1].Payload);
        Assert.True(first.RootElement.GetProperty("realizes").GetBoolean());
        Assert.Equal("6000", first.RootElement.GetProperty("plannedAtRealization").GetString());
        Assert.Equal("2026-06", first.RootElement.GetProperty("month").GetString());
        Assert.Equal("2350", first.RootElement.GetProperty("amount").GetString());
        Assert.False(second.RootElement.GetProperty("realizes").GetBoolean());
        Assert.NotEqual(
            first.RootElement.GetProperty("entryId").GetString(),
            second.RootElement.GetProperty("entryId").GetString());
    }

    [Fact]
    public void Grid_built_from_stored_data_matches_the_grid_built_in_memory()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), 1);
        _store.AddGroup(bills);
        _store.AddItem(water);
        _store.AddItem(salary);
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));
        _store.AddEntry(water.Id, M(2026, 1), TL(540), D(2026, 1, 15));
        _store.AddEntry(_market.Id, M(2026, 2), TL(2000), D(2026, 2, 3));
        _store.AddEntry(_market.Id, M(2026, 2), TL(2500), D(2026, 2, 13));
        _store.AddEntry(salary.Id, M(2026, 2), TL(50000), D(2026, 2, 1));

        var year = new BudgetYear(2026, 1);
        var today = D(2026, 2, 20);
        var calendar = _store.Calendar;
        var expectedRecords = new[]
        {
            CellRecord.Realized(_rent, M(2026, 1), TL(15000), D(2026, 1, 5), calendar),
            CellRecord.Realized(water, M(2026, 1), TL(540), D(2026, 1, 15), calendar),
            CellRecord.Realized(salary, M(2026, 2), TL(50000), D(2026, 2, 1), calendar),
            CellRecord.WithSubEntry(_market, M(2026, 2), new SubEntry(TL(2000), D(2026, 2, 3)), calendar),
        };
        expectedRecords[3].AddSubEntry(new SubEntry(TL(2500), D(2026, 2, 13)));

        var expected = PaymentGrid.Build(year, [_rent, _market, water, salary], [bills], expectedRecords, today, calendar);
        var stored = PaymentGrid.Build(year, _store.LoadItems(), _store.LoadGroups(), _store.LoadRecords(year), today, calendar);

        Assert.Equal(Snapshot(expected), Snapshot(stored));
    }

    private static string[] Snapshot(PaymentGrid grid) =>
        grid.IncomeRows.Concat(grid.ExpenseRows).SelectMany(Lines)
            .Concat(grid.MonthTotals.Select((t, i) => $"total {i}: {t.For(Try).Income} {t.For(Try).Expense}"))
            .ToArray();

    private static IEnumerable<string> Lines(GridRow row) => row switch
    {
        ItemRow item => [$"{item.Item.Name}: {string.Join(" | ", item.Cells.Select(c => $"{c.Status} {c.Planned} {c.Actual} {c.Effective}"))}"],
        GroupRow group => new[] { $"{group.Group.Name}: {group.AnnualTotal}" }.Concat(group.Children.SelectMany(Lines)),
        _ => throw new InvalidOperationException(),
    };
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAILS with `'BudgetStore' does not contain a definition for 'AddEntry'` (and `RecordOf`, `LoadRecords`, `UndoRealization`).

- [ ] **Step 3: Implement the record operations**

`src/HomeCoffer.Data/BudgetStore.Records.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The realized cells whose month falls in the budget year.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetYear year) =>
        ReadRecords("c.month BETWEEN $first AND $last", command =>
        {
            Add(command, "$first", Codec.Month(year.First));
            Add(command, "$last", Codec.Month(year.Last));
        });

    public CellRecord? RecordOf(ItemId item, BudgetMonth month) =>
        ReadRecords("c.item_id = $item AND c.month = $month", command =>
        {
            Add(command, "$item", Codec.Id(item.Value));
            Add(command, "$month", Codec.Month(month));
        }).SingleOrDefault();

    /// <summary>
    /// Adds an actual payment or receipt to a cell. The first one realizes the cell and freezes the plan valid
    /// now; later ones join it in order.
    /// </summary>
    /// <exception cref="ArgumentException">The amount is not in the item's currency.</exception>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    public void AddEntry(ItemId itemId, BudgetMonth month, Money amount, DateOnly date)
    {
        var item = LoadItem(itemId);
        var entry = new SubEntry(amount, date);
        var existing = RecordOf(itemId, month);
        var realizes = existing is null;
        // Let the domain validate the entry (currency) and decide the frozen plan before anything is written.
        var frozen = existing is null
            ? CellRecord.WithSubEntry(item, month, entry, Calendar).PlannedAtRealization
            : AddForValidation(existing, entry);
        var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;
        var entryId = Codec.Id(Guid.NewGuid());
        var payload = Payload.Write(w =>
        {
            w.WriteString("entryId", entryId);
            w.WriteString("itemId", Codec.Id(itemId.Value));
            w.WriteString("month", Codec.Month(month));
            w.WriteString("amount", Codec.Amount(amount.Amount));
            w.WriteString("currency", amount.Currency.Code);
            w.WriteString("date", Codec.Date(date));
            w.WriteBoolean("realizes", realizes);
            if (realizes)
            {
                w.WriteString("plannedAtRealization", planned);
            }
        });

        Write("SubEntryAdded", payload, transaction =>
        {
            if (realizes)
            {
                using var record = _database.Command(
                    "INSERT INTO cell_records (item_id, month, planned_at_realization) VALUES ($item, $month, $planned);",
                    transaction);
                Add(record, "$item", Codec.Id(itemId.Value));
                Add(record, "$month", Codec.Month(month));
                Add(record, "$planned", planned);
                record.ExecuteNonQuery();
            }

            using var insert = _database.Command(
                """
                INSERT INTO sub_entries (id, item_id, month, amount, date, seq)
                VALUES ($id, $item, $month, $amount, $date,
                        (SELECT COALESCE(MAX(seq), 0) + 1 FROM sub_entries WHERE item_id = $item AND month = $month));
                """, transaction);
            Add(insert, "$id", entryId);
            Add(insert, "$item", Codec.Id(itemId.Value));
            Add(insert, "$month", Codec.Month(month));
            Add(insert, "$amount", Codec.Amount(amount.Amount));
            Add(insert, "$date", Codec.Date(date));
            insert.ExecuteNonQuery();
        });
    }

    /// <summary>Undoes a realization: the record and all its entries go. Does nothing if the cell is not realized.</summary>
    public void UndoRealization(ItemId itemId, BudgetMonth month)
    {
        if (RecordOf(itemId, month) is null)
        {
            return;
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("itemId", Codec.Id(itemId.Value));
            w.WriteString("month", Codec.Month(month));
        });
        Write("RealizationUndone", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM cell_records WHERE item_id = $item AND month = $month;", transaction);
            Add(command, "$item", Codec.Id(itemId.Value));
            Add(command, "$month", Codec.Month(month));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Validates an entry against a loaded (throw-away) copy of the record; returns no plan.</summary>
    private static Money? AddForValidation(CellRecord loadedCopy, SubEntry entry)
    {
        loadedCopy.AddSubEntry(entry);
        return null;
    }

    private List<CellRecord> ReadRecords(string condition, Action<SqliteCommand> bind)
    {
        using var command = _database.Command(
            $"""
            SELECT c.item_id, c.month, i.currency, c.planned_at_realization, s.amount, s.date
            FROM cell_records c
            JOIN items i ON i.id = c.item_id
            JOIN sub_entries s ON s.item_id = c.item_id AND s.month = c.month
            WHERE {condition}
            ORDER BY c.item_id, c.month, s.seq;
            """);
        bind(command);

        var rows = new List<(string Item, string Month, Currency Currency, string? Plan, SubEntry Entry)>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var currency = Currency.Parse(reader.GetString(2));
                var entry = new SubEntry(new Money(Codec.ParseAmount(reader.GetString(4)), currency), Codec.ParseDate(reader.GetString(5)));
                rows.Add((reader.GetString(0), reader.GetString(1), currency, Text(reader, 3), entry));
            }
        }

        return rows
            .GroupBy(r => (r.Item, r.Month))
            .Select(cell =>
            {
                var first = cell.First();
                return CellRecord.Restore(
                    new ItemId(Guid.Parse(first.Item)),
                    first.Currency,
                    Codec.ParseMonth(first.Month),
                    first.Plan is { } plan ? new Money(Codec.ParseAmount(plan), first.Currency) : null,
                    cell.Select(r => r.Entry));
            })
            .ToList();
    }
}
```

`condition` is always one of the two literal strings above, never user input.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS, 24 tests (13 + 11).

- [ ] **Step 5: Run the whole solution**

Run: `dotnet build HomeCoffer.slnx -c Release && dotnet test --solution HomeCoffer.slnx -c Release --no-build`
Expected: build succeeds with 0 warnings; 81 domain + 24 data tests pass.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Store realizations and their entries

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Use the database in the app

**Files:**
- Delete: `src/HomeCoffer.App/Demo/DemoBudget.cs`
- Create: `src/HomeCoffer.App/Demo/DemoData.cs`
- Modify: `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/CellDetailsViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/MainWindow.axaml.cs`

**Interfaces:**
- Consumes: `BudgetDatabase.OpenFile`, `BudgetDatabase.DefaultPath`, `BudgetStore` (all public members from Tasks 3–4).
- Produces: `public static void DemoData.Seed(BudgetStore store, DateOnly today)`; `PaymentTrackingViewModel(BudgetStore store, TimeProvider time)`; `CellDetailsViewModel(BudgetStore store, ItemId itemId, BudgetMonth month, PaymentTrackingViewModel screen)`.

There is no app test project; this task is verified by building and by running the app.

- [ ] **Step 1: Replace `DemoBudget` with a seeder**

Delete `src/HomeCoffer.App/Demo/DemoBudget.cs` (`git rm`). Create `src/HomeCoffer.App/Demo/DemoData.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Demo;

/// <summary>
/// Fictional family budget written into an empty database on first run, until the setup wizard and item editing
/// exist. Everything planned before the current month is realized (with some variation); the current month is
/// partly realized. Delete the database file to start over.
/// </summary>
public static class DemoData
{
    public static void Seed(BudgetStore store, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(store);
        var calendar = store.Calendar;
        var tr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
        string N(string english, string turkish) => tr ? turkish : english;

        var lira = Currency.Parse("TRY");
        var dollar = Currency.Parse("USD");
        Money TL(decimal amount) => new(amount, lira);
        var year = calendar.YearOf(today);
        var first = year.First;

        Item Monthly(string name, ItemKind kind, Money amount, int? dueDay, GroupId? group = null) =>
            new(ItemId.New(), name, kind, amount.Currency, amount,
                Schedule.MonthBased(Frequency.Monthly, first.AddMonths(-24), dueDay, ScheduleEnd.Never)) { Group = group };

        var bills = new Group(GroupId.New(), N("Bills", "Faturalar"), ItemKind.Expense, lira, Parent: null);

        var salary = Monthly(N("Salary", "Maaş"), ItemKind.Income, TL(50000), dueDay: 1);
        var freelance = Monthly(N("Freelance work", "Serbest iş"), ItemKind.Income, TL(12000), dueDay: null);
        var rent = Monthly(N("Rent", "Kira"), ItemKind.Expense, TL(15000), dueDay: 5);
        var electricity = Monthly(N("Electricity", "Elektrik"), ItemKind.Expense, TL(900), dueDay: 20, bills.Id);
        var water = Monthly(N("Water", "Su"), ItemKind.Expense, TL(500), dueDay: 15, bills.Id);
        var internet = Monthly(N("Internet", "İnternet"), ItemKind.Expense, TL(450), dueDay: 10, bills.Id);
        var gas = new Item(ItemId.New(), N("Natural gas", "Doğalgaz"), ItemKind.Expense, lira, TL(1400),
            Schedule.MonthBased(Frequency.EveryTwoMonths, first, dueDay: 25, ScheduleEnd.Never)) { Group = bills.Id };
        var market = Monthly(N("Groceries", "Market"), ItemKind.Expense, TL(6000), dueDay: null);
        var phone = new Item(ItemId.New(), N("Phone installment", "Telefon taksiti"), ItemKind.Expense, lira, TL(2500),
            Schedule.MonthBased(Frequency.Monthly, first.AddMonths(-7), dueDay: 12, ScheduleEnd.AfterOccurrences(12)));
        var insurance = new Item(ItemId.New(), N("Car insurance", "Kasko"), ItemKind.Expense, lira, TL(9000),
            Schedule.MonthBased(Frequency.Yearly, first.AddMonths(2), dueDay: 15, ScheduleEnd.Never));
        var service = new Item(ItemId.New(), N("Car service", "Araç bakımı"), ItemKind.Expense, lira, TL(8000),
            Schedule.OneTime(first.AddMonths(8)));
        var streaming = Monthly(N("Streaming", "Dizi aboneliği"), ItemKind.Expense, new Money(15, dollar), dueDay: 12);

        Item[] items = [salary, freelance, rent, electricity, water, internet, gas, market, phone, insurance, service, streaming];
        store.AddGroup(bills);
        foreach (var item in items)
        {
            store.AddItem(item);
        }

        var current = calendar.MonthOf(today);
        var random = new Random(2026);
        foreach (var item in items)
        {
            foreach (var occurrence in item.Schedule.OccurrencesIn(calendar, year))
            {
                if (occurrence.Month >= current || store.RecordOf(item.Id, occurrence.Month) is not null)
                {
                    continue;
                }

                var planned = item.PlannedAmount!.Value;
                var paidOn = occurrence.DueDate ?? calendar.RangeOf(occurrence.Month).Start.AddDays(10);
                if (item == market)
                {
                    store.AddEntry(item.Id, occurrence.Month, TL(1200 + random.Next(0, 800)), paidOn.AddDays(-8));
                    store.AddEntry(item.Id, occurrence.Month, TL(2000 + random.Next(0, 900)), paidOn.AddDays(2));
                    store.AddEntry(item.Id, occurrence.Month, TL(1800 + random.Next(0, 1200)), paidOn.AddDays(12));
                }
                else
                {
                    // Bills vary a little; the rest is paid as planned.
                    var amount = item.Group == bills.Id
                        ? planned with { Amount = Math.Round(planned.Amount * (decimal)(0.9 + random.NextDouble() * 0.2)) }
                        : planned;
                    store.AddEntry(item.Id, occurrence.Month, amount, paidOn);
                }
            }
        }

        // The current month is under way: salary and rent are in, groceries partly spent, freelance partly paid.
        var range = calendar.RangeOf(current);
        store.AddEntry(salary.Id, current, TL(50000), range.Start);
        store.AddEntry(rent.Id, current, TL(15000), range.Start.AddDays(4));
        store.AddEntry(market.Id, current, TL(2350), range.Start.AddDays(2));
        store.AddEntry(freelance.Id, current, TL(5000), range.Start.AddDays(1));
    }
}
```

(Same data as the old `DemoBudget`, written through the store.)

- [ ] **Step 2: Switch `PaymentTrackingViewModel` to the store**

In `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs`:
- Replace `using HomeCoffer.App.Demo;` with `using HomeCoffer.Data;`.
- Replace the field and constructor head:

```csharp
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly HashSet<GroupId> _collapsed = [];
    private PaymentGrid? _grid;

    public PaymentTrackingViewModel(BudgetStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
```

- `private PeriodCalendar Calendar => _store.Calendar;`
- In `Rebuild`, the first line becomes:

```csharp
        _grid = PaymentGrid.Build(SelectedYear, _store.LoadItems(), _store.LoadGroups(), _store.LoadRecords(SelectedYear), Today, Calendar, ShowAll);
```

- `OpenDetails` body: `Details = new CellDetailsViewModel(_store, item, month, this);`
- `QuickRealize` body:

```csharp
        var item = _store.LoadItem(itemId);
        var cell = CellEvaluator.Evaluate(item, month, _store.RecordOf(itemId, month), Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(itemId, month, planned, Today);
            Rebuild();
        }
```

- [ ] **Step 3: Switch `CellDetailsViewModel` to the store**

In `src/HomeCoffer.App/ViewModels/CellDetailsViewModel.cs`:
- Replace `using HomeCoffer.App.Demo;` with `using HomeCoffer.Data;`.
- Field `private readonly DemoBudget _budget;` → `private readonly BudgetStore _store;`
- Constructor:

```csharp
    public CellDetailsViewModel(BudgetStore store, ItemId itemId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store;
        _item = store.LoadItem(itemId);
```

  (rest of the constructor unchanged)
- Every remaining `_budget.` becomes `_store.` (`_budget.Calendar` → `_store.Calendar`, `_budget.RecordOf` → `_store.RecordOf`, `_budget.AddEntry` → `_store.AddEntry`, `_budget.UndoRealization` → `_store.UndoRealization`). Method names are identical, so this is a rename only.

- [ ] **Step 4: Open the database in `MainWindow`**

Replace `src/HomeCoffer.App/Views/MainWindow.axaml.cs`:

```csharp
using Avalonia.Controls;
using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;

namespace HomeCoffer.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var time = TimeProvider.System;
        var database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
        Closed += (_, _) => database.Dispose();
        var store = new BudgetStore(database, time);
        if (store.IsEmpty)
        {
            DemoData.Seed(store, DateOnly.FromDateTime(time.GetLocalNow().DateTime));
        }

        PaymentTracking.DataContext = new PaymentTrackingViewModel(store, time);
    }
}
```

- [ ] **Step 5: Build and test**

Run: `dotnet build HomeCoffer.slnx -c Release && dotnet test --solution HomeCoffer.slnx -c Release --no-build`
Expected: 0 warnings, 0 errors; all tests pass. `grep -rn DemoBudget src tests` prints nothing.

- [ ] **Step 6: Verify in the running app**

Run: `dotnet run --project src/HomeCoffer.Desktop`
Check:
1. The grid shows the same demo data as before (first start creates `~/.local/share/HomeCoffer/homecoffer.db` on Linux).
2. Realize a planned cell (Space), add an entry in a cell's panel, undo another cell. Close the app.
3. Start it again: all three changes are still there.
4. `sqlite3 ~/.local/share/HomeCoffer/homecoffer.db "SELECT kind, COUNT(*) FROM change_log GROUP BY kind;"` (if `sqlite3` is installed) lists `GroupAdded`, `ItemAdded`, `SubEntryAdded`, `RealizationUndone`.
5. Delete the file, start again: demo data is back.

- [ ] **Step 7: Commit**

```bash
git add -A src/HomeCoffer.App
git commit -m "Keep payment tracking data in the local database

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
