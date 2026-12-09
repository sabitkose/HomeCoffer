using Microsoft.Data.Sqlite;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

/// <summary>Opening an older file brings it to the latest version without changing any stored cell.</summary>
public sealed class MigrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "homecoffer-tests", Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_folder, "homecoffer.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Version_1_cells_and_entries_survive_the_migration_unchanged()
    {
        var item = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, "PRAGMA user_version = 1;");
            Exec(raw, $"""
                INSERT INTO items (id, name, kind, currency, planned_amount, group_id, sort_order, frequency, start_month,
                                   start_date, due_day, due_date, end_kind, end_date, end_count)
                VALUES ('{item}', 'Rent', 'Expense', 'TRY', '15000', NULL, 1, 'Monthly', '2026-01', NULL, 5, NULL, 'Never', NULL, NULL);
                INSERT INTO cell_records (item_id, month, planned_at_realization) VALUES ('{item}', '2026-01', '15000');
                INSERT INTO sub_entries (id, item_id, month, amount, date, seq)
                VALUES ('{Guid.NewGuid()}', '{item}', '2026-01', '10000', '2026-01-05', 1),
                       ('{Guid.NewGuid()}', '{item}', '2026-01', '5000', '2026-01-09', 2);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        var record = Assert.Single(store.LoadRecords(new Domain.Periods.BudgetYear(2026, 1)));
        Assert.Equal(item, record.Line.Value);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(new[] { TL(10000), TL(5000) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal("cell_records", database.Scalar("SELECT \"table\" FROM pragma_foreign_key_list('sub_entries');"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM pragma_foreign_key_check;"));
    }

    [Fact]
    public void Undo_still_removes_the_entries_after_the_migration()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = NewStore(database);
        var rent = Monthly("Rent", Domain.Tracking.ItemKind.Expense, TL(15000));
        store.AddItem(rent);
        store.AddEntry(rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        store.UndoRealization(rent.Id, M(2026, 1));

        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM sub_entries;"));
    }

    [Fact]
    public void Version_2_cards_and_cells_survive_the_migration_to_version_3()
    {
        var card = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, Migrations.Scripts[1]);
            Exec(raw, "PRAGMA user_version = 2;");
            Exec(raw, $"""
                INSERT INTO cards (id, name, currency, due_day, estimated_statement, start_month, closing_day, credit_limit,
                                   future_installments, interest_rate, interest_period, closed_month, sort_order)
                VALUES ('{card}', 'Everyday card', 'TRY', 15, '12000', '2026-01', NULL, NULL, NULL, NULL, 'Monthly', NULL, 1);
                INSERT INTO cell_records (line_id, month, planned_at_realization) VALUES ('{card}', '2026-01', '12000');
                INSERT INTO sub_entries (id, line_id, month, amount, date, seq)
                VALUES ('{Guid.NewGuid()}', '{card}', '2026-01', '12000', '2026-01-15', 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        Assert.Equal("Everyday card", Assert.Single(store.LoadCards()).Name);
        Assert.Equal(TL(12000), Assert.Single(store.LoadRecords(new Domain.Periods.BudgetYear(2026, 1))).Actual);
        Assert.Empty(store.LoadDebts());
    }

    [Fact]
    public void Version_3_personal_debts_survive_the_migration_to_version_4()
    {
        var debt = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, Migrations.Scripts[1]);
            Exec(raw, Migrations.Scripts[2]);
            Exec(raw, "PRAGMA user_version = 3;");
            Exec(raw, $"""
                INSERT INTO personal_debts (id, direction, counterparty, currency, total, start_remaining, monthly_amount, payment_day,
                                            due_date, interest_rate, interest_period, note, start_month, sort_order)
                VALUES ('{debt}', 'Debt', 'Brother', 'TRY', '12000', '12000', NULL, NULL, NULL, NULL, 'Yearly', NULL, '2026-01', 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        Assert.Equal("Brother", Assert.Single(store.LoadDebts()).Counterparty);
        Assert.Empty(store.LoadLoans());
    }

    [Fact]
    public void Version_4_loans_survive_the_migration_to_version_5()
    {
        var loan = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, Migrations.Scripts[1]);
            Exec(raw, Migrations.Scripts[2]);
            Exec(raw, Migrations.Scripts[3]);
            Exec(raw, "PRAGMA user_version = 4;");
            Exec(raw, $"""
                INSERT INTO loans (id, name, currency, interest_rate, interest_period, original_amount, total_instalments, note, sort_order)
                VALUES ('{loan}', 'Home loan', 'TRY', NULL, 'Yearly', NULL, NULL, NULL, 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        Assert.Equal("Home loan", Assert.Single(store.LoadLoans()).Name);
        Assert.Empty(store.LoadAssetStates());
    }

    [Fact]
    public void Version_5_assets_survive_the_migration_to_version_6()
    {
        var gold = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            for (var i = 0; i < 5; i++)
            {
                Exec(raw, Migrations.Scripts[i]);
            }

            Exec(raw, "PRAGMA user_version = 5;");
            Exec(raw, $"""
                INSERT INTO asset_accounts (id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, sort_order)
                VALUES ('{gold}', 'Gold', 'Metal', NULL, 'TRY', '20', '60000', '2025-06-01', 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        var state = Assert.Single(store.LoadAssetStates());
        Assert.Equal(gold, state.Asset.Id.Value);
        Assert.Null(state.Asset.CloseDate);
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM snapshots;"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM pragma_foreign_key_check;"));
    }

    [Fact]
    public void Version_6_metals_become_24_karat_gold_in_grams_and_rates_typed_by_hand_are_unknown()
    {
        var gold = Guid.NewGuid();
        var snapshot = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            for (var i = 0; i < 6; i++)
            {
                Exec(raw, Migrations.Scripts[i]);
            }

            Exec(raw, "PRAGMA user_version = 6;");
            Exec(raw, $"""
                INSERT INTO asset_accounts (id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, sort_order)
                VALUES ('{gold}', 'Gold', 'Metal', NULL, 'TRY', '20', '60000', '2025-06-01', 1);
                INSERT INTO snapshots (id, date) VALUES ('{snapshot}', '2026-01-01');
                INSERT INTO snapshot_rates (snapshot_id, unit, usd_per_unit) VALUES ('{snapshot}', 'XAU-g', '80');
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        var asset = Assert.Single(store.LoadAssetStates()).Asset;
        Assert.Equal(HomeCoffer.Domain.Assets.MetalSpec.GoldGram, asset.Metal);
        var rates = Assert.Single(store.LoadSnapshots()).Rates;
        Assert.Equal(80m, rates.RateOf(HomeCoffer.Domain.Snapshots.ValuationUnit.GoldGram));
        Assert.Empty(rates.ByHand);
    }

    [Fact]
    public void Version_7_accounts_are_shared_and_liquid_except_home_car_and_other()
    {
        var cash = Guid.NewGuid();
        var home = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            for (var i = 0; i < 7; i++)
            {
                Exec(raw, Migrations.Scripts[i]);
            }

            Exec(raw, "PRAGMA user_version = 7;");
            Exec(raw, $"""
                INSERT INTO asset_accounts (id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, sort_order)
                VALUES ('{cash}', 'Wallet', 'Cash', 'TRY', 'TRY', NULL, NULL, NULL, 1),
                       ('{home}', 'Home', 'Home', NULL, 'TRY', '1', '5000000', '2025-06-01', 2);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(10L, database.Scalar("PRAGMA user_version;"));
        var assets = store.LoadAssetStates().Select(s => s.Asset).ToArray();
        Assert.All(assets, a => Assert.Null(a.Owner));
        Assert.Equal([true, false], assets.Select(a => a.IsLiquid));
        Assert.Empty(store.LoadFamilyMembers());
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
