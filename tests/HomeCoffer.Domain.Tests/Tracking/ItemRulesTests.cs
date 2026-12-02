using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public sealed class ItemRulesTests
{
    private static readonly Group Home = new(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null);
    private static readonly Group Bills = new(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: Home.Id);
    private static readonly Group Subscriptions = new(GroupId.New(), "Subscriptions", ItemKind.Expense, Usd, Parent: null);
    private static readonly Group Work = new(GroupId.New(), "Work", ItemKind.Income, Try, Parent: null);
    private static readonly Group[] All = [Home, Bills, Subscriptions, Work];

    [Fact]
    public void Only_items_without_realized_cells_can_be_deleted()
    {
        Assert.True(ItemRules.CanDelete(hasRealizedCells: false));
        Assert.False(ItemRules.CanDelete(hasRealizedCells: true));
    }

    [Fact]
    public void Kind_and_currency_lock_once_a_cell_is_realized()
    {
        Assert.False(ItemRules.KindAndCurrencyLocked(hasRealizedCells: false));
        Assert.True(ItemRules.KindAndCurrencyLocked(hasRealizedCells: true));
    }

    [Fact]
    public void Compatible_groups_share_the_kind_and_currency()
    {
        Assert.Equal([Home, Bills], ItemRules.CompatibleGroups(ItemKind.Expense, Try, All));
        Assert.Equal([Subscriptions], ItemRules.CompatibleGroups(ItemKind.Expense, Usd, All));
        Assert.Equal([Work], ItemRules.CompatibleGroups(ItemKind.Income, Try, All));
    }

    [Fact]
    public void A_group_fits_only_its_own_kind_and_currency()
    {
        Assert.True(ItemRules.Fits(ItemKind.Expense, Try, Bills));
        Assert.False(ItemRules.Fits(ItemKind.Income, Try, Bills));
        Assert.False(ItemRules.Fits(ItemKind.Expense, Usd, Bills));
    }

    [Fact]
    public void A_group_name_is_taken_by_a_sibling_ignoring_case_and_spaces()
    {
        Assert.True(ItemRules.IsGroupNameTaken(" bills ", ItemKind.Expense, Home.Id, All));
        Assert.False(ItemRules.IsGroupNameTaken("Bills", ItemKind.Expense, parent: null, All));
        Assert.False(ItemRules.IsGroupNameTaken("Home", ItemKind.Income, parent: null, All));
        Assert.True(ItemRules.IsGroupNameTaken("HOME", ItemKind.Expense, parent: null, All));
    }
}
