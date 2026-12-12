using HomeCoffer.Domain.Family;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ChangeEntityTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public ChangeEntityTests() => _store = NewStore(_database);

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData("ItemChanged", """{"id":"a1"}""", "items:a1")]
    [InlineData("ItemDeleted", """{"id":"a1"}""", "items:a1")]
    [InlineData("CardClosed", """{"cardId":"c1","closedMonth":"2026-12"}""", "cards:c1")]
    [InlineData("StatementSet", """{"cardId":"c1","month":"2026-11"}""", "statements:c1:2026-11")]
    [InlineData("AssetClosed", """{"assetId":"s1","closeDate":"2026-12-01"}""", "assets:s1")]
    [InlineData("DebtDeleted", """{"debtId":"d1"}""", "debts:d1")]
    [InlineData("LoanDeleted", """{"loanId":"l1"}""", "loans:l1")]
    [InlineData("LoanPaymentUndone", """{"id":"p1","loanId":"l1","kind":"Instalment"}""", "loan_payments:p1")]
    [InlineData("RealizationUndone", """{"itemId":"i1","month":"2026-12"}""", "cells:i1:2026-12")]
    [InlineData("RealizationUndone", """{"debtId":"d1","month":"2026-12"}""", "cells:d1:2026-12")]
    [InlineData("SettingsChanged", """{"country":"TR"}""", "settings")]
    [InlineData("FamilyMembersChanged", """{"members":[]}""", "family")]
    [InlineData("FamilyMemberChanged", """{"id":"m1","name":"Ali","order":1}""", "family_members:m1")]
    [InlineData("SubEntryAdded", """{"entryId":"e1","itemId":"i1","month":"2026-12"}""", null)]
    public void A_row_names_the_record_it_modifies(string kind, string payload, string? expected) =>
        Assert.Equal(expected, ChangeEntity.Of(kind, payload));

    [Fact]
    public void Every_kind_the_store_writes_is_known()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/HomeCoffer.Data"));
        var kinds = Directory.GetFiles(root, "BudgetStore*.cs")
            .SelectMany(file => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "Write\\(\"(\\w+)\"")
                .Select(match => match.Groups[1].Value))
            .Distinct()
            .ToList();

        Assert.NotEmpty(kinds);
        var unmapped = kinds.Where(kind => ChangeEntity.Of(kind, """{"id":"x","cardId":"x","assetId":"x","debtId":"x","loanId":"x","month":"m"}""") is null)
            .Order().ToList();
        Assert.Equal(["SubEntryAdded"], unmapped);
    }

    [Fact]
    public void A_write_records_the_entity_version_and_what_the_device_had_seen()
    {
        var mum = new FamilyMember(FamilyMemberId.New(), "Mum");
        _store.SaveFamilyMembers([mum]);
        _store.SaveFamilyMembers([new FamilyMember(mum.Id, "Mother")]);

        var device = _database.DeviceId.ToString("D");
        Assert.Equal(2L, _database.Scalar("SELECT seq FROM entity_versions WHERE entity LIKE 'family_members:%';"));
        Assert.Equal(device, _database.Scalar("SELECT device_id FROM entity_versions WHERE entity LIKE 'family_members:%';"));
        Assert.Equal($$"""{"{{device}}":1}""", _database.Scalar("SELECT seen FROM change_log WHERE seq = 2;"));
        Assert.Equal($$"""{"{{device}}":0}""", _database.Scalar("SELECT seen FROM change_log WHERE seq = 1;"));
    }

    [Fact]
    public void Seen_includes_the_positions_applied_from_other_devices()
    {
        var other = Guid.NewGuid().ToString("D");
        _database.Execute($"INSERT INTO sync_positions (device_id, applied_seq) VALUES ('{other}', 7);");

        _store.SaveFamilyMembers([new FamilyMember(FamilyMemberId.New(), "Mum")]);

        var seen = (string)_database.Scalar("SELECT seen FROM change_log WHERE seq = 1;")!;
        Assert.Contains($"\"{other}\":7", seen, StringComparison.Ordinal);
        Assert.Contains($"\"{_database.DeviceId:D}\":0", seen, StringComparison.Ordinal);
    }

    [Fact]
    public void A_database_made_before_entity_versions_gets_them_from_its_log()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hc-{Guid.NewGuid():N}.db");
        try
        {
            using (var db = BudgetDatabase.OpenFile(path))
            {
                NewStore(db).SaveFamilyMembers([new FamilyMember(FamilyMemberId.New(), "Mum")]);
                db.Execute("DROP TABLE budget_years; DROP TABLE goals; DROP TABLE entity_versions; DROP TABLE conflicts; DROP TABLE sync_positions; ALTER TABLE change_log DROP COLUMN seen; PRAGMA user_version = 8;");
            }

            using var reopened = BudgetDatabase.OpenFile(path);
            Assert.Equal(1L, reopened.Scalar("SELECT COUNT(*) FROM entity_versions WHERE entity LIKE 'family_members:%';"));
        }
        finally
        {
            foreach (var file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*"))
            {
                File.Delete(file);
            }
        }
    }
}
