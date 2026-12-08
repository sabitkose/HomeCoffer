using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotTableTests
{
    private static readonly Currency Gbp = Currency.Parse("GBP");
    private static readonly Currency Eur = Currency.Parse("EUR");
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static Asset Account(string name, AssetKind kind, Currency? held = null)
    {
        var heldCurrency = kind is AssetKind.Cash or AssetKind.BankAccount or AssetKind.Currency ? held ?? Try : (Currency?)null;
        return new(AssetId.New(), name, kind, heldCurrency, kind.IsBalance() ? heldCurrency!.Value : Try);
    }

    private static Dictionary<AssetId, Asset> ById(params Asset[] assets) => assets.ToDictionary(a => a.Id);

    private static Snapshot Snap(DateOnly date, SnapshotAccountLine[] accounts, params SnapshotDebtLine[] lines) =>
        new(SnapshotId.New(), date, Rates(), accounts, lines);

    [Fact]
    public void Account_columns_follow_the_groups_then_the_name_and_skip_uncounted_accounts()
    {
        var home = Account("Home", AssetKind.Home);
        var pounds = Account("Pounds", AssetKind.Currency, Gbp);
        var gold = Account("Gold", AssetKind.Metal);
        var wallet = Account("Wallet", AssetKind.Cash);
        var bank = Account("Bank", AssetKind.BankAccount);
        var funds = Account("Funds", AssetKind.Investment);
        var neverCounted = Account("Car", AssetKind.Car);
        var assets = ById(home, pounds, gold, wallet, bank, funds, neverCounted);
        var older = Snap(D(2026, 5, 1), [new(home.Id, 5_000_000, Try), new(wallet.Id, 100)]);
        var newer = Snap(D(2026, 6, 1), [new(pounds.Id, 1500), new(gold.Id, 40), new(bank.Id, 9000), new(funds.Id, 70000, Try)]);

        var columns = SnapshotTable.Columns([older, newer], assets, Lira).Where(c => c.Group == SnapshotColumnGroup.Accounts);

        Assert.Equal(["Bank", "Wallet", "Gold", "Pounds", "Funds", "Home"], columns.Select(c => assets[c.Account!.Value].Name));
    }

    [Fact]
    public void Line_columns_are_one_per_source_named_as_in_the_newest_snapshot()
    {
        var loan = Guid.NewGuid();
        var friend = Guid.NewGuid();
        var card = Guid.NewGuid();
        SnapshotDebtLine Line(DebtSide side, DebtSource source, Guid? id, string? name, decimal amount, Currency? currency = null) =>
            new(Guid.NewGuid(), side, source, id, name, new Money(amount, currency ?? Try));
        var older = Snap(D(2026, 5, 1), [],
            Line(DebtSide.Debt, DebtSource.Overdue, null, null, 300),
            Line(DebtSide.Debt, DebtSource.Loan, loan, "Old loan name", 50000),
            Line(DebtSide.Receivable, DebtSource.PersonalDebt, friend, "Friend", 2000));
        var newer = Snap(D(2026, 6, 1), [],
            Line(DebtSide.Debt, DebtSource.Card, card, "Card", 7000),
            Line(DebtSide.Debt, DebtSource.Loan, loan, "Home loan", 48000),
            Line(DebtSide.Debt, DebtSource.Overdue, null, null, 20, Eur));

        var columns = SnapshotTable.Columns([older, newer], ById(), Lira);

        var receivable = Assert.Single(columns, c => c.Group == SnapshotColumnGroup.Receivables);
        Assert.Equal("Friend", receivable.Line!.Name);
        var debts = columns.Where(c => c.Group == SnapshotColumnGroup.Debts).Select(c => c.Line!).ToArray();
        Assert.Equal([DebtSource.Loan, DebtSource.Card, DebtSource.Overdue, DebtSource.Overdue], debts.Select(l => l.Source));
        Assert.Equal("Home loan", debts[0].Name);
        // Overdue columns: newest snapshot's currencies first, then older ones.
        Assert.Equal([Eur, Try], debts[2..].Select(l => l.Amount.Currency));
        Assert.Null(SnapshotTable.DebtLine(older, columns.Single(c => c.Line?.Source == DebtSource.Card)));
        Assert.Equal(50000, SnapshotTable.DebtLine(older, columns.Single(c => c.Line?.Source == DebtSource.Loan))!.Amount.Amount);
    }

    [Fact]
    public void Currency_totals_add_money_accounts_per_unit_main_first_gold_last()
    {
        var wallet = Account("Wallet", AssetKind.Cash);
        var bank = Account("Bank", AssetKind.BankAccount);
        var pounds = Account("Pounds", AssetKind.Currency, Gbp);
        var euros = Account("Euros", AssetKind.Cash, Eur);
        var gold = Account("Gold", AssetKind.Metal);
        var funds = Account("Funds", AssetKind.Investment);
        var assets = ById(wallet, bank, pounds, euros, gold, funds);
        var snapshot = Snap(D(2026, 6, 1),
            [new(wallet.Id, 1000), new(bank.Id, 9000), new(pounds.Id, 1500), new(gold.Id, 40), new(funds.Id, 70000, Try)]);
        var other = Snap(D(2026, 5, 1), [new(euros.Id, 200)]);

        var columns = SnapshotTable.Columns([snapshot, other], assets, Lira).Where(c => c.Group == SnapshotColumnGroup.CurrencyTotals).ToArray();

        Assert.Equal([Lira, ValuationUnit.Of(Eur), ValuationUnit.Of(Gbp), GoldGram], columns.Select(c => c.Unit!.Value));
        // Funds are not a money account: 1,000 + 9,000 only.
        Assert.Equal(10000, SnapshotTable.CurrencyTotal(snapshot, columns[0], assets));
        Assert.Null(SnapshotTable.CurrencyTotal(snapshot, columns[1], assets));
        Assert.Equal(40, SnapshotTable.CurrencyTotal(snapshot, columns[3], assets));
    }

    [Fact]
    public void Groups_come_in_order_and_account_cells_are_found_by_account()
    {
        var wallet = Account("Wallet", AssetKind.Cash);
        var assets = ById(wallet);
        var counted = Snap(D(2026, 6, 1), [new(wallet.Id, 1000)], Receivable("Friend", 500), Debt("Loan", 900));
        var empty = Snap(D(2026, 5, 1), []);

        var columns = SnapshotTable.Columns([empty, counted], assets, Lira);

        Assert.Equal([SnapshotColumnGroup.Accounts, SnapshotColumnGroup.Receivables, SnapshotColumnGroup.Debts, SnapshotColumnGroup.CurrencyTotals],
            columns.Select(c => c.Group));
        Assert.Equal(1000, SnapshotTable.AccountLine(counted, columns[0])!.Amount);
        Assert.Null(SnapshotTable.AccountLine(empty, columns[0]));
    }

    [Fact]
    public void Narrowing_to_an_owner_keeps_its_accounts_and_drops_receivables_and_debts()
    {
        var mum = new HomeCoffer.Domain.Family.FamilyMemberId(Guid.NewGuid());
        var wallet = Account("Wallet", AssetKind.Cash) with { Owner = mum };
        var bank = Account("Bank", AssetKind.BankAccount);
        var assets = ById(wallet, bank);
        var snapshot = Snap(D(2026, 6, 1), [new(wallet.Id, 100), new(bank.Id, 9000)], SnapshotFixture.Debt("Loan", 5000));

        var mine = SnapshotTable.AccountsOnly(snapshot, assets, a => a.Owner == mum);

        Assert.NotNull(mine);
        Assert.Equal([wallet.Id], mine.Accounts.Select(l => l.Account));
        Assert.Empty(mine.Lines);
        Assert.Equal(snapshot.Id, mine.Id);
        Assert.Null(SnapshotTable.AccountsOnly(Snap(D(2026, 5, 1), [new(bank.Id, 1)]), assets, a => a.Owner == mum));
    }
}
