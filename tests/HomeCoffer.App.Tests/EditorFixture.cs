using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

/// <summary>
/// An in-memory budget on 10 June 2026: Salary (income, TRY), Rent (expense, TRY, realized in January),
/// Bills (expense group, TRY) with Electricity, and Netflix (expense, USD).
/// Inputs avoid culture-specific separators ("1500", not "1,500.00") so tests pass in any culture.
/// </summary>
public abstract class EditorFixture : IDisposable
{
    protected static readonly Currency Try = Currency.Parse("TRY");
    protected static readonly Currency Usd = Currency.Parse("USD");

    /// <summary>The fixture's clock: 10 June 2026.</summary>
    protected static readonly TimeProvider Time = new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero));

    protected EditorFixture()
    {
        Database = BudgetDatabase.OpenInMemory();
        Store = new BudgetStore(Database, Time);
        Bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        Salary = Monthly("Salary", ItemKind.Income, new Money(50000, Try));
        Rent = Monthly("Rent", ItemKind.Expense, new Money(15000, Try));
        Electricity = Monthly("Electricity", ItemKind.Expense, new Money(900, Try)) with { Group = Bills.Id };
        Netflix = Monthly("Netflix", ItemKind.Expense, new Money(15, Usd));
        Store.AddGroup(Bills);
        Store.AddItem(Salary);
        Store.AddItem(Rent);
        Store.AddItem(Electricity);
        Store.AddItem(Netflix);
        Store.AddEntry(Rent.Id, new BudgetMonth(2026, 1), new Money(15000, Try), new DateOnly(2026, 1, 5));
        Screen = new PaymentTrackingViewModel(Store, Time);
    }

    protected BudgetDatabase Database { get; }

    protected BudgetStore Store { get; }

    protected PaymentTrackingViewModel Screen { get; }

    protected Group Bills { get; }

    protected Item Salary { get; }

    protected Item Rent { get; }

    protected Item Electricity { get; }

    protected Item Netflix { get; }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Database.Dispose();
        }
    }

    protected ItemEditorViewModel NewEditor(ItemKind kind)
    {
        Screen.AddItem(kind);
        return Screen.Editor!;
    }

    protected ItemEditorViewModel EditorFor(Item item)
    {
        Screen.EditItem(item.Id);
        return Screen.Editor!;
    }

    private static Item Monthly(string name, ItemKind kind, Money amount) =>
        new(ItemId.New(), name, kind, amount.Currency, amount,
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 1), null, ScheduleEnd.Never));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
