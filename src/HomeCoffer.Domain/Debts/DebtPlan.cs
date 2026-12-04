using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

/// <summary>A personal debt with what changes it: increases and recorded payments (its realized cells).</summary>
public sealed record DebtState
{
    private DebtState(PersonalDebt debt, Money total, Money paid, IReadOnlyList<DebtIncrease> increases,
        IReadOnlyDictionary<BudgetMonth, CellRecord> records)
    {
        Debt = debt;
        Total = total;
        Paid = paid;
        Increases = increases;
        Records = records;
    }

    public PersonalDebt Debt { get; }

    /// <summary>The original total plus every increase.</summary>
    public Money Total { get; }

    /// <summary>Every recorded payment, in any month.</summary>
    public Money Paid { get; }

    /// <summary>This record's increases, by date.</summary>
    public IReadOnlyList<DebtIncrease> Increases { get; }

    /// <summary>The realized cells of this debt by month.</summary>
    public IReadOnlyDictionary<BudgetMonth, CellRecord> Records { get; }

    /// <summary>Remaining at start plus increases minus every recorded payment. Never stored.</summary>
    public Money Left => Debt.StartRemaining + (Total - Debt.Total) - Paid;

    /// <summary>Nothing is left (an overpayment counts as closed too).</summary>
    public bool IsClosed => Left.Amount <= 0m;

    public CellRecord? RecordOf(BudgetMonth month) => Records.GetValueOrDefault(month);

    /// <summary>Builds the state; increases and records of other lines are ignored.</summary>
    public static DebtState Of(PersonalDebt debt, IEnumerable<DebtIncrease> increases, IEnumerable<CellRecord> records)
    {
        ArgumentNullException.ThrowIfNull(debt);
        ArgumentNullException.ThrowIfNull(increases);
        ArgumentNullException.ThrowIfNull(records);
        LineId line = debt.Id;
        var own = records.Where(r => r.Line == line).ToDictionary(r => r.Month);
        var ownIncreases = increases.Where(i => i.Debt == debt.Id).OrderBy(i => i.Date).ToArray();
        var added = Money.Sum(ownIncreases.Select(i => i.Amount), debt.Currency);
        var paid = Money.Sum(own.Values.Select(r => r.Actual), debt.Currency);
        return new DebtState(debt, debt.Total + added, paid, ownIncreases, own);
    }
}

/// <summary>The plan of one unrealized month and its due date.</summary>
public sealed record DebtMonthPlan(BudgetMonth Month, Money Amount, DateOnly DueDate);

/// <summary>
/// The monthly plan of a personal debt. Realized months keep their frozen plan (see <see cref="CellRecord"/>); this
/// computes the plan of unrealized months from what is left:
/// <list type="bullet">
/// <item>With a monthly plan, the unrealized months from the start month, in order, each take the monthly amount or what
/// is still unassigned of what is left, whichever is smaller. Unpaid earlier (overdue) months come first; a partial
/// payment makes the plan run longer instead of carrying over.</item>
/// <item>Otherwise, with a due date, the month of the due date plans all that is left.</item>
/// <item>Otherwise nothing is planned.</item>
/// </list>
/// </summary>
public static class DebtPlan
{
    /// <summary>The month of the first payment day on or after today; without a payment day, this month.</summary>
    public static BudgetMonth StartMonthFor(int? paymentDay, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return paymentDay is { } day ? DueDays.FirstMonthOnOrAfter(day, today, calendar) : calendar.MonthOf(today);
    }

    /// <summary>The payment day in the month (monthly plan), or the due date if it falls in the month; otherwise null.</summary>
    public static DateOnly? DueDateIn(PersonalDebt debt, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(debt);
        ArgumentNullException.ThrowIfNull(calendar);
        if (debt.HasMonthlyPlan)
        {
            return DueDays.In(debt.PaymentDay!.Value, month, calendar);
        }

        return debt.DueDate is { } due && calendar.MonthOf(due) == month ? due : null;
    }

    /// <summary>
    /// The current plan of <paramref name="month"/> as if it were unrealized — what a first payment freezes. Null when
    /// nothing is planned.
    /// </summary>
    public static Money? PlanOf(DebtState state, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (month < debt.StartMonth || state.IsClosed)
        {
            return null;
        }

        if (debt.HasMonthlyPlan)
        {
            var unassigned = state.Left;
            for (var earlier = debt.StartMonth; earlier < month && !unassigned.IsZero; earlier = earlier.Next())
            {
                if (state.RecordOf(earlier) is null)
                {
                    unassigned -= Smaller(debt.MonthlyAmount!.Value, unassigned);
                }
            }

            return unassigned.IsZero ? null : Smaller(debt.MonthlyAmount!.Value, unassigned);
        }

        return debt.DueDate is { } due && calendar.MonthOf(due) == month ? state.Left : null;
    }

    /// <summary>The earliest unrealized month with a plan, or null when nothing is planned.</summary>
    public static DebtMonthPlan? NextPlanned(DebtState state, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (state.IsClosed)
        {
            return null;
        }

        BudgetMonth month;
        if (debt.HasMonthlyPlan)
        {
            // Realized months are finite, so an unrealized month comes after at most that many.
            month = debt.StartMonth;
            while (state.RecordOf(month) is not null)
            {
                month = month.Next();
            }
        }
        else if (debt.DueDate is { } due && calendar.MonthOf(due) >= debt.StartMonth && state.RecordOf(calendar.MonthOf(due)) is null)
        {
            month = calendar.MonthOf(due);
        }
        else
        {
            return null;
        }

        return PlanOf(state, month, calendar) is { } amount
            ? new DebtMonthPlan(month, amount, DueDateIn(debt, month, calendar)!.Value)
            : null;
    }

    private static Money Smaller(Money a, Money b) => a < b ? a : b;
}
