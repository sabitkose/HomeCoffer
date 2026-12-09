using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>One currency of the debt summary (Debts screen and Dashboard); the last two lines are null when zero.</summary>
public sealed class DebtTotalsViewModel(DebtTotals totals)
{
    public string Currency { get; } = totals.Currency.Code;

    public string TotalText { get; } = DisplayText.AmountWithCurrency(totals.Total);

    public string ThisMonthText { get; } = DisplayText.AmountWithCurrency(totals.ThisMonth);

    public string? OverdueEarlierText { get; } = totals.OverdueEarlier.IsZero ? null : DisplayText.AmountWithCurrency(totals.OverdueEarlier);

    public string? ReceivableText { get; } = totals.Receivable.IsZero ? null : DisplayText.AmountWithCurrency(totals.Receivable);
}

/// <summary>This month's income, expense and difference of one currency, potential included, with today's difference.</summary>
public sealed class MonthTotalsRowViewModel(CurrencyTotals totals)
{
    public string Currency { get; } = totals.Currency.Code;

    public string IncomeText { get; } = DisplayText.AmountWithCurrency(totals.Income);

    public string ExpenseText { get; } = DisplayText.AmountWithCurrency(totals.Expense);

    public string DifferenceText { get; } = DisplayText.AmountWithCurrency(totals.Difference);

    public bool IsNegative { get; } = totals.Difference.Amount < 0;

    /// <summary>"now 12,400 TRY"; null without potential amounts.</summary>
    public string? NowText { get; } = totals.IncludesPotential
        ? DisplayText.Format(Strings.Total_Now, DisplayText.AmountWithCurrency(totals.DifferenceWithoutPotential))
        : null;
}

/// <summary>A payment due soon: name, due date and amount.</summary>
public sealed class UpcomingRowViewModel(Payable payable)
{
    public string Name { get; } = payable.Name;

    public string DueText { get; } = payable.DueDate is { } due ? DisplayText.Date(due) : "";

    public string AmountText { get; } = DisplayText.AmountWithCurrency(payable.Amount);
}

/// <summary>Amounts of several currencies on one line: "18,800 TRY · 15 USD".</summary>
internal static class CurrencyAmounts
{
    public static string Text(IEnumerable<Money> amounts) => string.Join(" · ", amounts
        .GroupBy(a => a.Currency)
        .Select(g => DisplayText.AmountWithCurrency(Money.Sum(g, g.Key))));
}

/// <summary>
/// A row of the Debts screen's OVERDUE or THIS MONTH'S DEBTS list. Overdue rows of earlier months carry their month; loan
/// instalments, card statements and personal debt payments say whose part they are, since their totals are counted there.
/// </summary>
public sealed class PayableRowViewModel(Payable payable, bool showsMonth)
{
    public string Name { get; } = (payable.IsPotential ? DisplayText.Format(Strings.Debts_Remaining, payable.Name) : payable.Name)
        + (showsMonth ? " · " + DisplayText.MonthLong(payable.Month) : "");

    public string AmountText { get; } = DisplayText.AmountWithCurrency(payable.Amount);

    /// <summary>"due 10/06/2026", "potential", or empty without a due date.</summary>
    public string DueText { get; } = payable.IsPotential ? Strings.Debts_Potential
        : payable.DueDate is { } due ? DisplayText.Format(Strings.Debts_Due, DisplayText.Date(due)) : "";

    public bool IsOverdue { get; } = payable.Status == CellStatus.Overdue;

    /// <summary>"part of the loan" and the like; null for expense items.</summary>
    public string? PartOfText { get; } = payable.Source switch
    {
        PayableSource.Loan => Strings.Debts_PartOfLoan,
        PayableSource.Card => Strings.Debts_PartOfCard,
        PayableSource.PersonalDebt => Strings.Debts_PartOfPersonalDebt,
        _ => null,
    };
}

/// <summary>One currency's row of the "My assets" box: the total gain or loss and the best and worst account.</summary>
public sealed class GainRowViewModel(GainSummary summary)
{
    private static string Signed(Money money) => (money.Amount > 0 ? "+" : "") + DisplayText.AmountWithCurrency(money);

    public string TotalText { get; } = Signed(summary.Total);

    public bool IsLoss { get; } = summary.Total.Amount < 0;

    /// <summary>"Most gained: Gold +12,000 TRY"; null when no account gained.</summary>
    public string? BestText { get; } = summary.Best is { } best ? DisplayText.Format(Strings.Dashboard_GainBest, $"{best.Name} {Signed(best.Amount)}") : null;

    public string? WorstText { get; } = summary.Worst is { } worst ? DisplayText.Format(Strings.Dashboard_GainWorst, $"{worst.Name} {Signed(worst.Amount)}") : null;
}
