using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ChangeLogTests : IDisposable
{
    private readonly BudgetDatabase _a = BudgetDatabase.OpenInMemory();
    private readonly BudgetDatabase _b = BudgetDatabase.OpenInMemory();
    private readonly BudgetDatabase _c = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _storeA;
    private readonly BudgetStore _storeB;
    private readonly BudgetStore _storeC;

    public ChangeLogTests()
    {
        _storeA = NewStore(_a);
        _storeB = NewStore(_b);
        _storeC = NewStore(_c);
    }

    public void Dispose()
    {
        _a.Dispose();
        _b.Dispose();
        _c.Dispose();
    }

    /// <summary>Ships every row <paramref name="from"/> holds (its own and others') to <paramref name="to"/> until nothing more applies.</summary>
    private static void Pump(BudgetDatabase from, BudgetDatabase to)
    {
        var source = new ChangeLog(from);
        var target = new ChangeLog(to);
        bool progress;
        do
        {
            progress = false;
            foreach (var device in DevicesIn(from))
            {
                if (device == target.DeviceId)
                {
                    continue;
                }

                foreach (var row in source.Read(device, target.Position(device)))
                {
                    var outcome = target.Apply(row);
                    progress |= outcome is ApplyOutcome.Applied or ApplyOutcome.Conflict;
                    if (outcome == ApplyOutcome.NotYet)
                    {
                        break;
                    }
                }
            }
        }
        while (progress);
    }

    private static List<Guid> DevicesIn(BudgetDatabase database)
    {
        using var command = database.Command("SELECT DISTINCT device_id FROM change_log;");
        using var reader = command.ExecuteReader();
        var devices = new List<Guid>();
        while (reader.Read())
        {
            devices.Add(Guid.Parse(reader.GetString(0)));
        }

        return devices;
    }

    [Fact]
    public void Deleting_a_group_wins_over_a_rename_and_keeps_items_added_elsewhere()
    {
        var home = new Group(GroupId.New(), "Home", ItemKind.Expense, Try, null);
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, home.Id);
        _storeA.AddGroup(home);
        _storeA.AddGroup(bills);
        Pump(_a, _b);

        _storeA.DeleteGroup(bills.Id);
        _storeB.RenameGroup(bills.Id, "Utilities");
        _storeB.AddItem(Monthly("Water", ItemKind.Expense, TL(100), group: bills.Id));
        Pump(_b, _a);
        Pump(_a, _b);

        foreach (var store in new[] { _storeA, _storeB })
        {
            Assert.Equal(home.Id, Assert.Single(store.LoadGroups()).Id);
            Assert.Equal(home.Id, Assert.Single(store.LoadItems()).Group);
        }
    }

    private static Item Rent() => Monthly("Rent", ItemKind.Expense, TL(15000));

    [Fact]
    public void A_remote_row_changes_the_state_and_applying_it_again_does_nothing()
    {
        var rent = Rent();
        _storeA.AddItem(rent);
        var row = new ChangeLog(_a).Read(_a.DeviceId, 0)[0];
        var target = new ChangeLog(_b);

        Assert.Equal(ApplyOutcome.Applied, target.Apply(row));
        Assert.Equal(ApplyOutcome.Duplicate, target.Apply(row));

        Assert.Equal(rent, _storeB.LoadItem(rent.Id));
        Assert.Equal(1, target.Position(_a.DeviceId));
    }

    [Fact]
    public void A_row_waits_for_the_one_before_it()
    {
        _storeA.AddItem(Rent());
        _storeA.AddItem(Monthly("Market", ItemKind.Expense, TL(8000)));
        var rows = new ChangeLog(_a).Read(_a.DeviceId, 0);

        Assert.Equal(ApplyOutcome.NotYet, new ChangeLog(_b).Apply(rows[1]));
        Assert.Empty(_storeB.LoadItems());
    }

    [Fact]
    public void A_row_waits_for_what_its_writer_had_seen_from_another_device()
    {
        var rent = Rent();
        _storeA.AddItem(rent);
        Pump(_a, _b);
        _storeB.AddItem(Monthly("Market", ItemKind.Expense, TL(8000)));

        var fromB = new ChangeLog(_b).Read(_b.DeviceId, 0)[0];

        Assert.Equal(ApplyOutcome.NotYet, new ChangeLog(_c).Apply(fromB)); // C has not got A's row yet
        Pump(_a, _c);
        Assert.Equal(ApplyOutcome.Applied, new ChangeLog(_c).Apply(fromB));
        Assert.Equal(2, _storeC.LoadItems().Count);
    }

    [Fact]
    public void Adds_on_two_devices_both_stay()
    {
        _storeA.AddItem(Rent());
        _storeB.AddItem(Monthly("Market", ItemKind.Expense, TL(8000)));

        Pump(_a, _b);
        Pump(_b, _a);

        Assert.Equal(2, _storeA.LoadItems().Count);
        Assert.Equal(_storeA.LoadItems().Select(i => i.Id.Value).Order(), _storeB.LoadItems().Select(i => i.Id.Value).Order());
        Assert.Equal(0, new ChangeLog(_a).UnresolvedConflicts);
    }

    [Fact]
    public void Two_changes_to_one_record_without_seeing_each_other_conflict_and_both_devices_pick_the_same_value()
    {
        var rent = Rent();
        _storeA.AddItem(rent);
        Pump(_a, _b);

        _storeA.UpdateItem(rent with { Name = "Flat rent" });
        _storeB.UpdateItem(rent with { Name = "House rent" });
        Pump(_a, _b);
        Pump(_b, _a);

        Assert.Equal(_storeA.LoadItem(rent.Id).Name, _storeB.LoadItem(rent.Id).Name);
        Assert.Equal(1, new ChangeLog(_a).UnresolvedConflicts);
        Assert.Equal(1, new ChangeLog(_b).UnresolvedConflicts);
    }

    [Fact]
    public void A_change_after_seeing_the_other_change_is_not_a_conflict()
    {
        var rent = Rent();
        _storeA.AddItem(rent);
        Pump(_a, _b);
        _storeA.UpdateItem(rent with { Name = "Flat rent" });
        Pump(_a, _b);

        _storeB.UpdateItem(rent with { Name = "House rent" });
        Pump(_b, _a);

        Assert.Equal("House rent", _storeA.LoadItem(rent.Id).Name);
        Assert.Equal(0, new ChangeLog(_a).UnresolvedConflicts + new ChangeLog(_b).UnresolvedConflicts);
    }

    [Fact]
    public void A_change_beats_a_delete_made_without_seeing_it()
    {
        var rent = Rent();
        _storeA.AddItem(rent);
        Pump(_a, _b);

        _storeA.DeleteItem(rent.Id);
        _storeB.UpdateItem(rent with { Name = "House rent" });
        Pump(_a, _b);
        Pump(_b, _a);

        Assert.Equal("House rent", _storeA.LoadItem(rent.Id).Name);
        Assert.Equal("House rent", _storeB.LoadItem(rent.Id).Name);
    }

    private static FamilyMember Member(string name) => new(FamilyMemberId.New(), name);

    private static Asset Wallet(FamilyMemberId owner) => new(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try) { Owner = owner };

    [Fact]
    public void Members_added_on_two_devices_both_stay_in_the_same_order()
    {
        var mum = Member("Mum");
        _storeA.SaveFamilyMembers([mum]);
        Pump(_a, _b);

        _storeA.SaveFamilyMembers([mum, Member("Ali")]);
        _storeB.SaveFamilyMembers([mum, Member("Ece")]);
        Pump(_a, _b);
        Pump(_b, _a);

        Assert.Equal(3, _storeA.LoadFamilyMembers().Count);
        Assert.Equal(_storeA.LoadFamilyMembers(), _storeB.LoadFamilyMembers());
        Assert.Equal(0, new ChangeLog(_a).UnresolvedConflicts + new ChangeLog(_b).UnresolvedConflicts);
    }

    [Fact]
    public void A_rename_beats_a_delete_of_the_member_and_the_accounts_keep_their_owner()
    {
        var ali = Member("Ali");
        _storeA.SaveFamilyMembers([ali]);
        var wallet = Wallet(ali.Id);
        _storeA.AddAsset(wallet);
        Pump(_a, _b);

        _storeA.SaveFamilyMembers([]);
        _storeB.SaveFamilyMembers([new FamilyMember(ali.Id, "Alican")]);
        Pump(_a, _b);
        Pump(_b, _a);

        foreach (var store in new[] { _storeA, _storeB })
        {
            Assert.Equal("Alican", Assert.Single(store.LoadFamilyMembers()).Name);
            Assert.Equal(ali.Id, store.LoadAssetState(wallet.Id).Asset.Owner);
        }
    }

    [Fact]
    public void An_account_given_to_a_member_deleted_elsewhere_becomes_shared()
    {
        var ali = Member("Ali");
        _storeA.SaveFamilyMembers([ali]);
        Pump(_a, _b);

        _storeA.SaveFamilyMembers([]);
        var wallet = Wallet(ali.Id);
        _storeB.AddAsset(wallet);
        Pump(_a, _b);
        Pump(_b, _a);

        Assert.Null(_storeA.LoadAssetState(wallet.Id).Asset.Owner);
        Assert.Null(_storeB.LoadAssetState(wallet.Id).Asset.Owner);
    }

    [Fact]
    public void Own_rows_are_never_applied()
    {
        _storeA.AddItem(Rent());

        Assert.Throws<ArgumentException>(() => new ChangeLog(_a).Apply(new ChangeLog(_a).Read(_a.DeviceId, 0)[0]));
    }
}
