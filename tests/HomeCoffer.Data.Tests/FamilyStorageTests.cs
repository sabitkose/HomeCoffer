using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class FamilyStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public FamilyStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private static FamilyMember Member(string name) => new(FamilyMemberId.New(), name);

    [Fact]
    public void The_family_list_round_trips_in_order_and_is_logged()
    {
        var mum = Member("Mum");
        var dad = Member("Dad");

        _store.SaveFamilyMembers([dad, mum]);

        Assert.Equal([dad, mum], _store.LoadFamilyMembers());
        Assert.Equal("FamilyMembersChanged", Log(_database)[^1].Kind);
        Assert.Contains("\"name\":\"Dad\"", Log(_database)[^1].Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Saving_again_renames_reorders_and_adds()
    {
        var mum = Member("Mum");
        var dad = Member("Dad");
        _store.SaveFamilyMembers([mum, dad]);
        var ali = Member("Ali");

        _store.SaveFamilyMembers([dad, mum with { }, ali]);
        _store.SaveFamilyMembers([new FamilyMember(dad.Id, "Father"), mum, ali]);

        Assert.Equal(["Father", "Mum", "Ali"], _store.LoadFamilyMembers().Select(m => m.Name));
    }

    [Fact]
    public void Deleting_a_member_makes_its_accounts_shared()
    {
        var mum = Member("Mum");
        var ali = Member("Ali");
        _store.SaveFamilyMembers([mum, ali]);
        var gold = AssetStorageTests.Gold() with { Owner = ali.Id };
        var wallet = new Asset(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try) { Owner = mum.Id };
        _store.AddAsset(gold);
        _store.AddAsset(wallet);

        _store.SaveFamilyMembers([mum]);

        Assert.Equal([mum], _store.LoadFamilyMembers());
        Assert.Null(_store.LoadAssetState(gold.Id).Asset.Owner);
        Assert.Equal(mum.Id, _store.LoadAssetState(wallet.Id).Asset.Owner);
    }

    [Fact]
    public void Repeated_names_are_refused()
    {
        Assert.Throws<ArgumentException>(() => _store.SaveFamilyMembers([Member("Ali"), Member(" ali ")]));
        Assert.Empty(_store.LoadFamilyMembers());
    }

    [Fact]
    public void An_account_keeps_its_owner_and_liquid_flag()
    {
        var mum = Member("Mum");
        _store.SaveFamilyMembers([mum]);
        var fund = new Asset(AssetId.New(), "Pension", AssetKind.Investment, null, Try) { Owner = mum.Id, IsLiquid = false };

        _store.AddAsset(fund);
        Assert.Equal(fund, _store.LoadAssetState(fund.Id).Asset);

        var shared = fund with { Owner = null, IsLiquid = true };
        _store.UpdateAsset(shared);
        Assert.Equal(shared, _store.LoadAssetState(fund.Id).Asset);
        Assert.Contains("\"liquid\":true", Log(_database)[^1].Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void An_owner_outside_the_family_list_is_refused()
    {
        var stranger = AssetStorageTests.Gold() with { Owner = FamilyMemberId.New() };

        Assert.Throws<ArgumentException>(() => _store.AddAsset(stranger));
        Assert.Empty(_store.LoadAssetStates());
    }
}
