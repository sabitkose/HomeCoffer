using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;

namespace HomeCoffer.Domain.Tests.Tracking;

/// <summary>Shared helpers: fictional family data in TRY and USD, default calendar periods.</summary>
internal static class TrackingFixture
{
    public static readonly Currency Try = Currency.Parse("TRY");
    public static readonly Currency Usd = Currency.Parse("USD");
    public static readonly PeriodCalendar Calendar = new(PeriodSettings.Default);

    public static MoneyValue TL(decimal amount) => new(amount, Try);

    public static MoneyValue Dollars(decimal amount) => new(amount, Usd);

    public static BudgetMonth M(int y, int m) => new(y, m);

    public static DateOnly D(int y, int m, int d) => new(y, m, d);

    public static Item Monthly(string name, ItemKind kind, MoneyValue planned, int? dueDay = null, BudgetMonth? start = null) =>
        new(ItemId.New(), name, kind, planned.Currency, planned,
            Schedule.MonthBased(Frequency.Monthly, start ?? M(2026, 1), dueDay, ScheduleEnd.Never));

    public static CellView Evaluate(Item item, BudgetMonth month, CellRecord? record, DateOnly today) =>
        CellEvaluator.Evaluate(item, month, record, today, Calendar);
}
