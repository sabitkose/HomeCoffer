using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

/// <summary>A TRY debt to "Brother" of 12,000, started January 2026; optionally 5,000 a month on the 15th.</summary>
internal static class DebtFixture
{
    public static PersonalDebt NewDebt(decimal total = 12000, decimal? monthly = null, int? day = null, DateOnly? due = null,
        BudgetMonth? start = null, DebtDirection direction = DebtDirection.Debt) =>
        new(PersonalDebtId.New(), direction, "Brother", Try, TL(total), TL(total), start ?? M(2026, 1))
        {
            MonthlyAmount = monthly is { } amount ? TL(amount) : null,
            PaymentDay = day,
            DueDate = due,
        };

    /// <summary>A realized debt cell: paid <paramref name="paid"/> against the frozen plan <paramref name="plan"/>.</summary>
    public static CellRecord Paid(PersonalDebt debt, BudgetMonth month, MoneyValue paid, MoneyValue? plan = null) =>
        CellRecord.Start(debt.Id, debt.Currency, month, plan, new SubEntry(paid, new DateOnly(month.Year, month.Month, 1)));
}
